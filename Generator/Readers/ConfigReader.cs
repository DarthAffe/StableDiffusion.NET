using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace StableDiffusion.NET.Generator;

public sealed partial class ConfigReader
{
    #region Constants

    private const string ROOT = "OptConfig";

    #endregion

    #region Properties & Fields

    private readonly Dictionary<string, List<ConfigField>> _structs = [];
    private readonly Dictionary<string, Dictionary<string, string>> _constructors = [];

    #endregion

    #region Constructors

    public ConfigReader(string header, string source)
    {
        foreach (Match match in StructRegex().Matches(header))
            _structs[match.Groups["name"].Value] = ReadFields(CppHelper.GetBody(header, match));

        if (!_structs.ContainsKey(ROOT)) throw new GeneratorException($"config.h: {ROOT} not found.");

        source = CppHelper.StripComments(source);
        foreach (Match match in ConstructorRegex().Matches(source))
        {
            string name = match.Groups["name"].Value;
            _constructors[name] = ReadAssignments(name, CppHelper.GetBody(source, match));
        }
    }

    #endregion

    #region Methods

    public string? GetFieldType(string path) => GetField(path)?.Type;

    public string? GetComment(string path) => GetField(path)?.Comment;

    // Position in the native struct, unknown fields are last
    public int GetIndex(string? path)
    {
        int separator = path?.LastIndexOf('.') ?? -1;
        if (separator < 0) return int.MaxValue;

        ConfigField? parent = GetField(path![..separator]);
        if ((parent == null) || !_structs.TryGetValue(GetTypeName(parent), out List<ConfigField>? fields)) return int.MaxValue;

        int index = fields.FindIndex(x => x.Name == path[(separator + 1)..]);

        return index >= 0 ? index : int.MaxValue;
    }

    public string? GetDefault(string path)
    {
        string type = ROOT;
        string[] parts = path.Split('.');

        for (int i = 0; i < parts.Length; i++)
        {
            // Outer constructors run last and therefore win
            if (_constructors.TryGetValue(type, out Dictionary<string, string>? assignments)
             && assignments.TryGetValue(string.Join('.', parts[i..]), out string? value))
                return value;

            ConfigField? field = GetField(type, parts[i]);
            if (field == null) return null;
            if (i == (parts.Length - 1)) return field.Default;

            type = GetTypeName(field);
        }

        return null;
    }

    private ConfigField? GetField(string path)
    {
        string type = ROOT;
        ConfigField? field = null;

        foreach (string part in path.Split('.'))
        {
            field = GetField(type, part);
            if (field == null) return null;

            type = GetTypeName(field);
        }

        return field;
    }

    private ConfigField? GetField(string type, string name) => _structs.GetValueOrDefault(type)?.FirstOrDefault(x => x.Name == name);

    private static string GetTypeName(ConfigField field) => field.Type.Replace("sd::", "");

    private static List<ConfigField> ReadFields(string body)
    {
        List<ConfigField> fields = [];
        List<string> comments = [];

        foreach (string line in body.Split('\n').Select(x => x.Trim()))
        {
            if (line.StartsWith("//", StringComparison.Ordinal))
            {
                comments.Add(line.TrimStart('/').Trim());
                continue;
            }

            Match match = FieldRegex().Match(line);
            if (match.Success)
            {
                if (match.Groups["comment"].Success)
                    comments.Add(match.Groups["comment"].Value.Trim());

                string? defaultValue = null;
                if (match.Groups["empty"].Success)
                    defaultValue = "{}";
                else if (match.Groups["value"].Success)
                    defaultValue = match.Groups["value"].Value.Trim();

                string? comment = comments.Count > 0 ? string.Join(' ', comments) : null;

                fields.Add(new ConfigField(match.Groups["name"].Value, match.Groups["type"].Value, defaultValue, comment));
            }

            comments.Clear();
        }

        return fields;
    }

    private Dictionary<string, string> ReadAssignments(string owner, string body)
    {
        Dictionary<string, string> assignments = [];
        foreach (Match match in AssignmentRegex().Matches(body))
        {
            string target = match.Groups["target"].Value;
            string value = match.Groups["value"].Value.Trim();

            List<ConfigField>? members = null;
            if (value.StartsWith('{'))
            {
                ConfigField? field = GetField(owner, target);
                if (field != null)
                    members = _structs.GetValueOrDefault(GetTypeName(field));
            }

            if (members == null)
            {
                assignments[target] = value;
                continue;
            }

            foreach ((ConfigField member, string memberValue) in members.Zip(CppHelper.SplitArguments(value, 0)))
                assignments[$"{target}.{member.Name}"] = memberValue;
        }

        return assignments;
    }

    [GeneratedRegex(@"struct (?<name>\w+)\s*\{")]
    private static partial Regex StructRegex();

    [GeneratedRegex(@"(?<name>\w+)::\k<name>\(\)\s*\{")]
    private static partial Regex ConstructorRegex();

    [GeneratedRegex(@"^(?:const\s+)?(?:enum\s+)?(?<type>[\w:]+)(?:\s*\*)?\s+(?<name>\w+)\s*(?:(?<empty>\{\})|=\s*(?<value>[^;]+))?;(?:\s*//(?<comment>.*))?$")]
    private static partial Regex FieldRegex();

    [GeneratedRegex(@"(?<target>[\w.]+)\s*=\s*(?<value>[^;]+);")]
    private static partial Regex AssignmentRegex();

    #endregion
}