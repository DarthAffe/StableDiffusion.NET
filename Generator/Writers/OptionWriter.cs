using System.Collections.Generic;
using System.Linq;

namespace StableDiffusion.NET.Generator;

internal static class OptionWriter
{
    public static string Write(ManagedClass type)
    {
        string method = $$"""
                          extension({{type.Name}} parameter)
                          {
                              public void Write(NativeOptions options)
                              {
                          {{CodeHelper.Indent(GenerateBody(type), 2)}}
                              }
                          }
                          """;

        if (type.Properties.Any(x => x.Spec.IsObsolete))
            method = $"""
                      #pragma warning disable CS0618 // Obsolete options are still set, removed ones cause a native error instead of being silently ignored
                      {method}
                      #pragma warning restore CS0618
                      """;

        return $$"""
                 {{CodeHelper.CreateHeader()}}

                 namespace StableDiffusion.NET;

                 internal static class {{type.Name}}Writer
                 {
                 {{CodeHelper.Indent(method, 1)}}
                 }
                 """;
    }

    private static string GenerateBody(ManagedClass type)
    {
        List<string> blocks = [];

        ManagedProperty[] values = [.. type.Properties.Where(x => x.ItemType == null)];
        if (values.Length > 0)
            blocks.Add(CodeHelper.JoinLines(values.Select(GenerateSetter)));

        foreach (ManagedProperty list in type.Properties.Where(x => x.ItemType != null))
            blocks.Add($"""
                        if (parameter.{list.Name}.Count > 0)
                            options.{GetSetter(list)}("{list.Spec.Key}", parameter.{list.Name});
                        """);

        if (type.Groups.Count > 0)
            blocks.Add(CodeHelper.JoinLines(type.Groups.Select(x => $"parameter.{x.Property}.Write(options);")));

        if (type.IsRoot)
            blocks.Add("""
                       foreach ((string key, object value) in parameter.Options)
                           options.Set(key, value);
                       """);

        return CodeHelper.JoinBlocks(blocks);
    }

    private static string GenerateSetter(ManagedProperty property)
    {
        string value = $"parameter.{property.Name}";
        if (property.Enum != null)
            value += property.Default != null ? ".ToNativeName()" : "?.ToNativeName()";

        if (property.Default != null)
            value += $", {(property.Enum != null ? $"\"{property.NativeDefault}\"" : property.Default)}";

        return $"options.{GetSetter(property)}(\"{property.Spec.Key}\", {value});";
    }

    private static string GetSetter(ManagedProperty property)
    {
        switch (property.Spec.Type)
        {
            case OptionType.Tensor when property.Spec.IsVideoTensor:
                return "SetFrames";

            case OptionType.Tensor when property.IsMask:
                return "SetMask";

            case OptionType.Tensor:
                return "SetImage";

            case OptionType.Tensors:
                return "SetImages";

            case OptionType.String when property.IsPath:
                return "SetPath";

            default:
                return $"Set{property.Spec.Type}";
        }
    }
}