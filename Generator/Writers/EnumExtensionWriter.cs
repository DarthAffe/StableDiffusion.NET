using System.Collections.Generic;
using System.Linq;

namespace StableDiffusion.NET.Generator;

internal static class EnumExtensionWriter
{
    public static string Write(IEnumerable<ManagedEnum> types)
    {
        List<string> methods = [];
        foreach (ManagedEnum type in types.Where(x => x.HasNativeNames))
            methods.Add(type.NameFunction != null ? GenerateNativeMethod(type) : GenerateMethod(type));

        return $$"""
                 {{CodeHelper.CreateHeader("Edit EnumExtension.Custom.cs instead.")}}

                 using System;

                 namespace StableDiffusion.NET;

                 internal static partial class EnumExtension
                 {
                 {{CodeHelper.Indent(CodeHelper.JoinBlocks(methods), 1)}}
                 }
                 """;
    }

    private static string GenerateMethod(ManagedEnum type)
    {
        string parameter = CodeHelper.ToParameterName(type.Name);
        IEnumerable<string> names = type.Members.Select(x => $"{type.Name}.{x.Name} => \"{x.NativeName}\",");

        return $$"""
                 extension({{type.Name}} {{parameter}})
                 {
                     public string ToNativeName()
                         => {{parameter}} switch
                         {
                 {{CodeHelper.Indent(CodeHelper.JoinLines(names), 3)}}
                             _ => throw new ArgumentOutOfRangeException(nameof({{parameter}}), {{parameter}}, null)
                         };
                 }
                 """;
    }

    private static string GenerateNativeMethod(ManagedEnum type)
    {
        string parameter = CodeHelper.ToParameterName(type.Name);

        List<string> checks = [$"if (!Enum.IsDefined({parameter})) throw new ArgumentOutOfRangeException(nameof({parameter}), {parameter}, null);"];

        ManagedEnumMember? auto = type.Members.FirstOrDefault(x => x.NativeName == "auto");
        if (auto != null)
            checks.Add($"if ({parameter} == {type.Name}.{auto.Name}) return \"auto\";");

        return $$"""
                 extension({{type.Name}} {{parameter}})
                 {
                     public string ToNativeName()
                     {
                 {{CodeHelper.Indent(CodeHelper.JoinLines(checks), 2)}}

                         return Native.{{type.NameFunction}}({{parameter}}) ?? throw new ArgumentOutOfRangeException(nameof({{parameter}}), {{parameter}}, null);
                     }
                 }
                 """;
    }
}