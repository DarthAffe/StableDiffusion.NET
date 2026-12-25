using System;
using System.Collections.Generic;
using System.Linq;

namespace StableDiffusion.NET.Generator;

internal static class ExtensionWriter
{
    public static string Write(ManagedClass root)
    {
        List<string> usings = ["using System;"];
        if (root.GetAllProperties().Any(x => (x.ItemType != null) && !x.IsSingleItem))
            usings.Add("using System.Collections.Generic;");
        if (root.GetAllProperties().Any(x => x.IsImage))
            usings.Add("using HPPH;");
        usings.Add("using JetBrains.Annotations;");

        return $$"""
                 {{CodeHelper.CreateHeader($"Edit {root.Extension}.Custom.cs instead.")}}
                 {{CodeHelper.DISABLE_DOC_WARNING}}

                 {{CodeHelper.JoinLines(usings)}}

                 namespace StableDiffusion.NET;

                 /// <summary>
                 /// methods to configure <see cref="{{root.Name}}" />
                 /// </summary>
                 [PublicAPI]
                 public static partial class {{root.Extension}}
                 {
                     extension({{root.Name}} parameter)
                     {
                 {{CodeHelper.Indent(GenerateMethods(root, root, "parameter", string.Empty), 2)}}

                         /// <inheritdoc cref="{{root.Name}}.Options" />
                         public {{root.Name}} WithOption(string key, object value)
                         {
                             ArgumentException.ThrowIfNullOrWhiteSpace(key);
                             ArgumentNullException.ThrowIfNull(value);

                             parameter.Options[key] = value;

                             return parameter;
                         }
                     }
                 }
                 """;
    }

    private static string GenerateMethods(ManagedClass root, ManagedClass type, string path, string prefix)
    {
        List<string> blocks = [];

        foreach (ManagedProperty property in type.Properties)
            blocks.Add(GenerateMethod(root, type, property, path, prefix));

        foreach (ManagedGroup group in type.Groups)
        {
            blocks.Add($"""
                        #region {group.With}

                        {GenerateMethods(root, group.Class, $"{path}.{group.Property}", group.With)}

                        #endregion
                        """);
        }

        return CodeHelper.JoinBlocks(blocks);
    }

    private static string GenerateMethod(ManagedClass root, ManagedClass type, ManagedProperty property, string path, string prefix)
    {
        string valueType = property.ItemType ?? property.Type.TrimEnd('?');
        string name = GetParameterName(property, prefix);

        bool isList = (property.ItemType != null) && !property.IsSingleItem;

        string parameter = $"{valueType} {name}";
        if (isList)
            parameter = $"params IEnumerable<{valueType}> {name}";
        else if (property.Spec.Type == OptionType.Bool)
            parameter = $"{parameter} = true";

        List<string> body = [];
        if (!property.IsValueType)
        {
            body.Add($"ArgumentNullException.ThrowIfNull({name});");
            body.Add(string.Empty);
        }

        if (property.ItemType == null)
            body.Add($"{path}.{property.Name} = {name};");
        else
            body.Add($"{path}.{property.Name}.{(isList ? "AddRange" : "Add")}({name});");

        string method = $$"""
                          public {{root.Name}} {{property.With}}({{parameter}})
                          {
                          {{CodeHelper.Indent(CodeHelper.JoinLines(body), 1)}}

                              return parameter;
                          }
                          """;

        List<string> lines = [];
        if (property.Doc != null)
            lines.Add($"/// <inheritdoc cref=\"{type.Name}.{property.Name}\" />");
        if (property.Spec.IsObsolete)
            lines.Add(CodeHelper.CreateObsoleteAttribute(property.Spec));
        lines.Add(method);

        return CodeHelper.JoinLines(lines);
    }

    private static string GetParameterName(ManagedProperty property, string prefix)
    {
        if (property.Type == "IImage?") return "image";
        if (property.Name.EndsWith("Path", StringComparison.Ordinal)) return CodeHelper.ToParameterName(property.Name);

        // The name of the group is already part of the method
        string name = property.With["With".Length..];
        if ((name != prefix) && name.StartsWith(prefix, StringComparison.Ordinal))
            name = name[prefix.Length..];

        name = CodeHelper.ToParameterName(name);

        return name == "parameter" ? "value" : name;
    }
}