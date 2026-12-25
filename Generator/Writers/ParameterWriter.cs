using System.Collections.Generic;
using System.Linq;

namespace StableDiffusion.NET.Generator;

internal static class ParameterWriter
{
    public static string Write(ManagedClass type)
    {
        return $$"""
                 {{CodeHelper.CreateHeader($"Add a {type.Name}.Custom.cs instead.")}}
                 {{CodeHelper.DISABLE_DOC_WARNING}}

                 {{CodeHelper.JoinLines(GetUsings(type))}}

                 namespace StableDiffusion.NET;

                 [PublicAPI]
                 public sealed partial class {{type.Name}}
                 {
                 {{CodeHelper.Indent(type.IsRoot ? GenerateRootBody(type) : GenerateBody(type), 1)}}
                 }
                 """;
    }

    private static List<string> GetUsings(ManagedClass type)
    {
        List<string> usings = [];

        if (type.Properties.Any(x => x.Spec.IsObsolete))
            usings.Add("using System;");

        if (type.IsRoot || type.Properties.Any(x => x.ItemType != null))
            usings.Add("using System.Collections.Generic;");

        if (type.Properties.Any(x => x.IsImage))
            usings.Add("using HPPH;");

        usings.Add("using JetBrains.Annotations;");

        return usings;
    }

    private static string GenerateRootBody(ManagedClass type)
        => $$"""
             #region Properties & Fields

             {{GenerateProperties(type)}}

             /// <summary>
             /// additional native options by key, they are applied last and override the properties
             /// </summary>
             public Dictionary<string, object> Options { get; } = [];

             #endregion
             """;

    private static string GenerateBody(ManagedClass type)
        => $$"""
             {{GenerateProperties(type)}}

             internal {{type.Name}}() { }
             """;

    private static string GenerateProperties(ManagedClass type)
    {
        List<string> properties = [];

        foreach (ManagedProperty property in type.Properties)
            properties.Add(GenerateProperty(property));

        foreach (ManagedGroup group in type.Groups)
            properties.Add($"public {group.Class.Name} {group.Property} {{ get; }} = new();");

        return CodeHelper.JoinBlocks(properties);
    }

    private static string GenerateProperty(ManagedProperty property)
    {
        List<string> lines = CodeHelper.CreateDoc(property.Doc);

        if (property.Spec.IsObsolete)
            lines.Add(CodeHelper.CreateObsoleteAttribute(property.Spec));

        string accessors = "{ get; set; }";
        if (property.ItemType != null)
            accessors = "{ get; } = [];";
        else if (property.Default != null)
            accessors = $"{{ get; set; }} = {property.Default};";

        lines.Add($"public {property.Type} {property.Name} {accessors}");

        return CodeHelper.JoinLines(lines);
    }
}