using System.Collections.Generic;
using System.Linq;

namespace StableDiffusion.NET.Generator;

internal static class EnumWriter
{
    public static string Write(ManagedEnum type)
    {
        List<string> header = [CodeHelper.CreateHeader(), CodeHelper.DISABLE_DOC_WARNING, string.Empty];
        if (type.Members.Any(x => x.Name.Contains('_')))
            header.Add("// ReSharper disable InconsistentNaming");

        return $$"""
                 {{CodeHelper.JoinLines(header)}}
                 namespace StableDiffusion.NET;

                 {{(type.IsInternal ? "internal" : "public")}} enum {{type.Name}}
                 {
                 {{CodeHelper.Indent(GenerateMembers(type), 1)}}
                 }
                 """;
    }

    private static string GenerateMembers(ManagedEnum type)
    {
        List<string> lines = [];
        for (int i = 0; i < type.Members.Count; i++)
        {
            ManagedEnumMember member = type.Members[i];

            // Only documented members are separated by an empty line
            if ((i > 0) && ((member.Doc != null) || (type.Members[i - 1].Doc != null)))
                lines.Add(string.Empty);

            string line = CodeHelper.EscapeKeyword(member.Name);
            if (member.Value != null)
                line += $" = {member.Value}";
            if (i < (type.Members.Count - 1))
                line += ",";

            lines.AddRange(CodeHelper.CreateDoc(member.Doc));
            lines.Add(line);
        }

        return CodeHelper.JoinLines(lines);
    }
}