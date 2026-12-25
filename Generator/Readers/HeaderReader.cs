using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CppAst;

namespace StableDiffusion.NET.Generator;

public static class HeaderReader
{
    #region Methods

    public static NativeApi Read(string path)
    {
        path = Path.GetFullPath(path);

        CppParserOptions options = new() { ParseMacros = true, TargetCpu = CppTargetCpu.X86_64 };
        options.AdditionalArguments.Add("-nostdinc"); // The stubs contain all we need, this way no C-toolchain is required
        options.IncludeFolders.Add(Path.Combine(AppContext.BaseDirectory, "Stubs"));

        CppCompilation compilation = CppParser.ParseFile(path, options);
        if (compilation.HasErrors) throw new GeneratorException($"{Path.GetFileName(path)}: {string.Join(Environment.NewLine, compilation.Diagnostics.Messages)}");

        string[] lines = File.ReadAllLines(path);
        string fileName = Path.GetFileName(path);

        List<NativeAlias> aliases = [];
        List<NativeDelegate> delegates = [];
        foreach (CppTypedef typedef in compilation.Typedefs.Where(x => IsDeclaredIn(x, fileName)))
        {
            CppFunctionType? function = GetFunctionType(typedef);
            if (function != null)
                delegates.Add(new NativeDelegate(typedef.Name, Convert(function.ReturnType), Convert(function.Parameters)));
            else if (typedef.ElementType is not CppClass) // Typedefs for structs are just the name of that struct
                aliases.Add(new NativeAlias(typedef.Name, Convert(typedef.ElementType)));
        }

        List<NativeConstant> constants = [];
        foreach (CppMacro macro in compilation.Macros.Where(x => IsDeclaredIn(x, fileName)))
            if (long.TryParse(macro.Value, out _))
                constants.Add(new NativeConstant(macro.Name, macro.Value));

        List<NativeEnum> enums = [];
        foreach (CppEnum type in compilation.Enums.Where(x => IsDeclaredIn(x, fileName)))
            enums.Add(new NativeEnum(type.Name, [.. type.Items.Select(x => new NativeEnumMember(x.Name, x.Value))]));

        // typedef struct sd_opt sd_opt_t; - the typedef is the name used everywhere
        Dictionary<string, string> typedefNames = compilation.Typedefs.Where(x => x.ElementType is CppClass).ToDictionary(x => ((CppClass)x.ElementType).Name, x => x.Name);

        List<NativeStruct> structs = [];
        List<string> handles = [];
        foreach (CppClass type in compilation.Classes.Where(x => IsDeclaredIn(x, fileName)))
        {
            if (type.IsDefinition)
                structs.Add(ConvertStruct(type, type.Name));
            else
                handles.Add(typedefNames.GetValueOrDefault(type.Name, type.Name));
        }

        List<NativeFunction> functions = [];
        foreach (CppFunction function in compilation.Functions.Where(x => IsDeclaredIn(x, fileName)))
            functions.Add(new NativeFunction(function.Name, Convert(function.ReturnType), Convert(function.Parameters), GetSection(function, lines)));

        return new NativeApi(constants, aliases, enums, structs, handles, delegates, functions);
    }

    private static bool IsDeclaredIn(CppElement element, string fileName) => string.Equals(Path.GetFileName(element.Span.Start.File), fileName, StringComparison.OrdinalIgnoreCase);

    private static NativeStruct ConvertStruct(CppClass type, string name)
    {
        List<NativeStruct> nestedTypes = [];
        List<NativeField> fields = [];

        foreach (CppField field in type.Fields)
        {
            if (field.IsBitField) throw new GeneratorException($"Bit-fields are not supported ({name}.{field.Name}).");

            if (field.Type is CppClass { IsAnonymous: true } anonymousType)
            {
                string nestedName = $"{field.Name}_t";
                nestedTypes.Add(ConvertStruct(anonymousType, nestedName));
                fields.Add(new NativeField(field.Name, new NativeType(NativeTypeKind.Struct, nestedName, 0, false), field.Offset));
            }
            else
                fields.Add(new NativeField(field.Name, Convert(field.Type), field.Offset));
        }

        return new NativeStruct(name, type.ClassKind == CppClassKind.Union, type.SizeOf, fields, nestedTypes);
    }

    private static List<NativeParameter> Convert(IEnumerable<CppParameter> parameters) =>
        [.. parameters.Select(x => new NativeParameter(x.Name, Convert(x.Type)))];

    private static NativeType Convert(CppType type)
    {
        int depth = 0;
        bool isConst = false;
        bool isPointerConst = false;

        while (true)
        {
            if (type is CppPointerType pointer)
            {
                depth++;
                type = pointer.ElementType;
            }
            else if (type is CppQualifiedType qualified)
            {
                if ((qualified.Qualifier == CppTypeQualifier.Const) && (depth > 0))
                {
                    if (qualified.ElementType is CppPointerType)
                        isPointerConst = true;
                    else
                        isConst = true;
                }

                type = qualified.ElementType;
            }
            else
                break;
        }

        (NativeTypeKind kind, string name) = GetKindAndName(type);

        return new NativeType(kind, name, depth, isConst, isPointerConst);
    }

    private static (NativeTypeKind kind, string name) GetKindAndName(CppType type)
    {
        switch (type)
        {
            case CppTypedef typedef when GetFunctionType(typedef) != null:
                return (NativeTypeKind.Delegate, typedef.Name);

            case CppTypedef { ElementType: CppClass { IsDefinition: true } } typedef:
                return (NativeTypeKind.Struct, typedef.Name);

            case CppTypedef typedef when IsHandle(typedef):
                return (NativeTypeKind.Handle, typedef.Name);

            case CppTypedef typedef:
                return (NativeTypeKind.Primitive, typedef.Name);

            case CppClass @class:
                return (@class.IsDefinition ? NativeTypeKind.Struct : NativeTypeKind.Handle, @class.Name);

            case CppEnum @enum:
                return (NativeTypeKind.Enum, @enum.Name);

            case CppPrimitiveType primitive:
                return primitive.Kind switch
                {
                    CppPrimitiveKind.Void => (NativeTypeKind.Void, "void"),
                    CppPrimitiveKind.Bool => (NativeTypeKind.Bool, "bool"),
                    CppPrimitiveKind.Char => (NativeTypeKind.Char, "char"),
                    CppPrimitiveKind.Int => (NativeTypeKind.Primitive, "int"),
                    CppPrimitiveKind.Float => (NativeTypeKind.Primitive, "float"),
                    CppPrimitiveKind.Double => (NativeTypeKind.Primitive, "double"),
                    _ => throw new GeneratorException($"Unknown primitive type '{primitive}'.")
                };

            default:
                throw new GeneratorException($"Unknown type '{type}'.");
        }
    }

    // Handles can also be typedefs of other handles, e.g. sd_ctx_opt_t -> sd_opt_t -> struct sd_opt
    private static bool IsHandle(CppTypedef typedef)
    {
        if (typedef.ElementType is CppTypedef inner) return IsHandle(inner);

        return typedef.ElementType is CppClass { IsDefinition: false };
    }

    private static CppFunctionType? GetFunctionType(CppTypedef typedef) => (typedef.ElementType as CppPointerType)?.ElementType as CppFunctionType;

    // Sections start with a comment surrounded by empty lines
    private static string? GetSection(CppElement declaration, string[] lines)
    {
        for (int i = declaration.Span.Start.Line - 2; i > 0; i--)
            if (lines[i].StartsWith("//", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(lines[i - 1]) && string.IsNullOrWhiteSpace(lines[i + 1]))
                return lines[i].TrimStart('/').Trim();

        return null;
    }

    #endregion
}