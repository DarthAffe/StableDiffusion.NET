using System;
using System.Collections.Generic;
using System.Linq;

namespace StableDiffusion.NET.Generator;

internal sealed class NativeWriter
{
    #region Constants

    private const int MAX_PARAMETERS_PER_LINE = 4;

    #endregion

    #region Properties & Fields

    private static readonly Dictionary<string, string> PRIMITIVES = new()
    {
        ["size_t"] = "nuint",
        ["int8_t"] = "sbyte",
        ["uint8_t"] = "byte",
        ["int16_t"] = "short",
        ["uint16_t"] = "ushort",
        ["int32_t"] = "int",
        ["uint32_t"] = "uint",
        ["int64_t"] = "long",
        ["uint64_t"] = "ulong"
    };

    private readonly NativeApi _api;
    private readonly ManagedModel _model;

    #endregion

    #region Constructors

    public NativeWriter(NativeApi api, ManagedModel model)
    {
        this._api = api;
        this._model = model;
    }

    #endregion

    #region Methods

    public string Write()
    {
        IEnumerable<string> aliases = GetAliases().Select(x => $"using {x.Key} = {x.Value};");
        IEnumerable<string> constants = _api.Constants.Select(x => $"internal const int {x.Name} = {x.Value};");
        IEnumerable<string> structs = _api.Structs.Select(GenerateStruct);
        IEnumerable<string> handles = _api.Handles.Select(x => $"internal struct {x};");
        IEnumerable<string> delegates = _api.Delegates.Select(GenerateDelegate);

        return $$"""
                 {{CodeHelper.CreateHeader("Handwritten parts belong to Native.Load.cs.")}}

                 #pragma warning disable IDE1006
                 // ReSharper disable InconsistentNaming
                 // ReSharper disable ArrangeTypeMemberModifiers
                 // ReSharper disable UseSymbolAlias

                 using System.Runtime.InteropServices;
                 using System.Runtime.InteropServices.Marshalling;

                 namespace StableDiffusion.NET;

                 {{CodeHelper.JoinLines(aliases)}}

                 internal static unsafe partial class Native
                 {
                     #region Constants

                 {{CodeHelper.Indent(CodeHelper.JoinLines(constants), 1)}}

                     #endregion

                     internal static class Types
                     {
                 {{CodeHelper.Indent(CodeHelper.JoinBlocks(structs), 2)}}

                 {{CodeHelper.Indent(CodeHelper.JoinLines(handles), 2)}}
                     }

                     #region Delegates

                 {{CodeHelper.Indent(CodeHelper.JoinBlocks(delegates), 1)}}

                     #endregion

                     #region Methods

                 {{CodeHelper.Indent(GenerateFunctions(), 1)}}

                     #endregion
                 }
                 """;
    }

    private SortedDictionary<string, string> GetAliases()
    {
        SortedDictionary<string, string> aliases = new(StringComparer.Ordinal);

        foreach (ManagedEnum type in _model.Enums.Where(x => _api.Enums.Any(n => n.Name == x.NativeName)))
            aliases[type.NativeName] = type.Name;

        List<NativeType> signatureTypes = GetSignatureTypes();

        foreach (NativeStruct type in _api.Structs.Where(x => signatureTypes.Any(t => t.Name == x.Name)))
            aliases[type.Name] = $"Native.Types.{type.Name}";

        foreach (string handle in _api.Handles)
            aliases[handle] = $"Native.Types.{handle}";

        foreach (NativeAlias alias in _api.Aliases)
            aliases[alias.Name] = alias.Target.Kind switch
            {
                NativeTypeKind.Handle => $"Native.Types.{ResolveAlias(alias.Target.Name)}",
                NativeTypeKind.Primitive => PRIMITIVES.GetValueOrDefault(alias.Target.Name, alias.Target.Name),
                _ => throw new GeneratorException($"Unknown typedef '{alias.Name}'.")
            };

        foreach (NativeType type in signatureTypes.Concat(_api.Structs.SelectMany(GetFieldTypes)))
            if ((type.Kind == NativeTypeKind.Primitive) && PRIMITIVES.TryGetValue(type.Name, out string? managed))
                aliases[type.Name] = managed;

        return aliases;
    }

    private string ResolveAlias(string name)
    {
        NativeAlias? alias = _api.Aliases.FirstOrDefault(x => x.Name == name);

        return alias == null ? name : ResolveAlias(alias.Target.Name);
    }

    private List<NativeType> GetSignatureTypes()
    {
        List<NativeType> types = [];

        foreach (NativeFunction function in _api.Functions)
            types.AddRange([function.ReturnType, .. function.Parameters.Select(x => x.Type)]);

        foreach (NativeDelegate type in _api.Delegates)
            types.AddRange([type.ReturnType, .. type.Parameters.Select(x => x.Type)]);

        return types;
    }

    private static IEnumerable<NativeType> GetFieldTypes(NativeStruct type) => [.. type.Fields.Select(x => x.Type), .. type.NestedTypes.SelectMany(GetFieldTypes)];

    private static string GenerateStruct(NativeStruct type)
    {
        List<string> fields = [];
        foreach (NativeField field in type.Fields)
        {
            if (type.IsUnion)
                fields.Add($"[FieldOffset({field.Offset})]");

            fields.Add($"public {GetFieldType(field.Type)} {CodeHelper.EscapeKeyword(field.Name)};");
        }

        string content = CodeHelper.JoinBlocks([CodeHelper.JoinLines(fields), .. type.NestedTypes.Select(GenerateStruct)]);

        return $$"""
                 [StructLayout(LayoutKind.{{(type.IsUnion ? "Explicit" : "Sequential")}})]
                 internal struct {{type.Name}}
                 {
                 {{CodeHelper.Indent(content, 1)}}
                 }
                 """;
    }

    private static string GenerateDelegate(NativeDelegate type)
    {
        List<string> lines = ["[UnmanagedFunctionPointer(CallingConvention.Cdecl)]"];

        string? returnAttribute = GetReturnAttribute(type.ReturnType);
        if (returnAttribute != null)
            lines.Add(returnAttribute);

        lines.Add($"internal delegate {GetReturnType(type.ReturnType)} {type.Name}({string.Join(", ", type.Parameters.Select(x => GenerateParameter(x, false)))});");

        return CodeHelper.JoinLines(lines);
    }

    private string GenerateFunctions()
    {
        List<string> blocks = [];

        string? section = _api.Functions[0].Section;
        foreach (NativeFunction function in _api.Functions)
        {
            if (function.Section != section)
                blocks.Add("//");

            section = function.Section;
            blocks.Add(GenerateFunction(function));
        }

        return CodeHelper.JoinBlocks(blocks);
    }

    private static string GenerateFunction(NativeFunction function)
    {
        List<string> lines = [$"[LibraryImport(LIB_NAME, EntryPoint = \"{function.Name}\")]"];

        string? returnAttribute = GetReturnAttribute(function.ReturnType);
        if (returnAttribute != null)
            lines.Add(returnAttribute);

        string signature = $"internal static partial {GetReturnType(function.ReturnType)} {function.Name}(";
        string separator = function.Parameters.Count > MAX_PARAMETERS_PER_LINE ? $",\n{new string(' ', signature.Length)}" : ", ";
        lines.Add($"{signature}{string.Join(separator, function.Parameters.Select(x => GenerateParameter(x, true)))});");

        return CodeHelper.JoinLines(lines);
    }

    private static string GenerateParameter(NativeParameter parameter, bool allowOut)
    {
        NativeType type = parameter.Type;
        string name = CodeHelper.EscapeKeyword(parameter.Name);

        if (type.IsString) return $"[MarshalAs(UnmanagedType.LPUTF8Str)] string? {name}";
        if (IsBool(type)) return $"[MarshalAs(UnmanagedType.I1)] bool {name}";
        if ((type.Kind == NativeTypeKind.Delegate) && (type.PointerDepth == 0)) return $"{type.Name}? {name}";

        if (allowOut && IsOutput(type))
        {
            NativeType target = type with { PointerDepth = type.PointerDepth - 1 };

            return IsBool(target)
                       ? $"[MarshalAs(UnmanagedType.I1)] out bool {name}"
                       : $"out {GetFieldType(target)} {name}";
        }

        return $"{GetFieldType(type)} {name}";
    }

    private static string GetFieldType(NativeType type)
    {
        string pointer = new('*', type.PointerDepth);

        return type.Kind switch
        {
            NativeTypeKind.Bool => $"sbyte{pointer}",
            NativeTypeKind.Char => $"byte{pointer}",
            NativeTypeKind.Delegate => "void*",
            _ => $"{type.Name}{pointer}"
        };
    }

    private static string GetReturnType(NativeType type)
    {
        if (type.IsString) return "string?";
        if (IsBool(type)) return "bool";

        return GetFieldType(type);
    }

    private static string? GetReturnAttribute(NativeType type)
    {
        // The default marshaller would free the string, but it's owned by the native library
        if (type.IsString) return "[return: MarshalUsing(typeof(BorrowedUtf8StringMarshaller))]";
        if (IsBool(type)) return "[return: MarshalAs(UnmanagedType.I1)]";

        return null;
    }

    private static bool IsBool(NativeType type) => (type.Kind == NativeTypeKind.Bool) && (type.PointerDepth == 0);

    // Constant pointers are arrays
    private static bool IsOutput(NativeType type)
    {
        if (type.PointerDepth == 1)
            return !type.IsConst && type.Kind is NativeTypeKind.Primitive or NativeTypeKind.Bool or NativeTypeKind.Enum;

        if (type.PointerDepth == 2)
            return type.Kind switch
            {
                NativeTypeKind.Handle => !type.IsConst,
                NativeTypeKind.Char => true,
                NativeTypeKind.Void => !type.IsPointerConst,
                _ => false
            };

        return false;
    }

    #endregion
}