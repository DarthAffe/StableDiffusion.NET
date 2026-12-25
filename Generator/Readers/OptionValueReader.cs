using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace StableDiffusion.NET.Generator;

public sealed partial class OptionValueReader
{
    #region Properties & Fields

    // Values and enums by the name of the function parsing them
    private readonly Dictionary<string, string[]> _values = [];
    private readonly Dictionary<string, string> _enums = [];

    private readonly Dictionary<string, string[]> _constants = [];
    private readonly Dictionary<string, string> _comments = [];

    #endregion

    #region Constructors

    public OptionValueReader(IEnumerable<string> headers, IEnumerable<string> sources)
    {
        foreach (string header in headers)
        {
            ReadConstants(CppHelper.StripComments(header));
            ReadComments(header);
        }

        foreach (string source in sources)
            ReadValues(CppHelper.StripComments(source));
    }

    #endregion

    #region Methods

    public IReadOnlyList<string>? GetValues(string parseFunction) => _values.GetValueOrDefault(parseFunction);

    public string? GetEnum(string parseFunction) => _enums.GetValueOrDefault(parseFunction);

    public IReadOnlyList<string>? GetConstants(string nativeEnum) => _constants.GetValueOrDefault(nativeEnum);

    public string? GetComment(string constant) => _comments.GetValueOrDefault(constant);

    // Resolves a native constant like CUDA_RNG to the name used in options
    public string? GetName(string parseFunction, string constant)
    {
        string? nativeEnum = GetEnum(parseFunction);
        if ((nativeEnum == null) || !_constants.TryGetValue(nativeEnum, out string[]? constants)) return null;

        int index = Array.IndexOf(constants, constant);

        return index >= 0 ? _values[parseFunction].ElementAtOrDefault(index) : null;
    }

    private void ReadConstants(string header)
    {
        foreach (Match match in EnumRegex().Matches(header))
        {
            string name = match.Groups["name"].Success ? match.Groups["name"].Value : match.Groups["typedef"].Value;
            string[] members = match.Groups["members"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

            _constants[name] = [.. members.Select(x => x.Split('=')[0].Trim())];
        }
    }

    // Comments are either in the lines before a constant or behind it
    private void ReadComments(string header)
    {
        foreach (Match match in CommentedEnumRegex().Matches(header))
        {
            List<string> comments = [];
            foreach (string line in match.Groups["members"].Value.Split('\n').Select(x => x.Trim()))
            {
                if (line.StartsWith("//", StringComparison.Ordinal))
                {
                    // Removed constants are often just commented out
                    if (!RemovedConstantRegex().IsMatch(line))
                        comments.Add(line.TrimStart('/').Trim());

                    continue;
                }

                Match constant = ConstantRegex().Match(line);
                if (constant.Success)
                {
                    if (constant.Groups["comment"].Success)
                        comments.Add(constant.Groups["comment"].Value.Trim());

                    if (comments.Count > 0)
                        _comments[constant.Groups["name"].Value] = string.Join(' ', comments);
                }

                comments.Clear();
            }
        }
    }

    private void ReadValues(string source)
    {
        Dictionary<string, string[]> tables = [];
        foreach (Match match in TableRegex().Matches(source))
            tables[match.Groups["name"].Value] = ReadTable(match);

        foreach (Match match in ParseFunctionRegex().Matches(source))
        {
            string name = match.Groups["name"].Value;
            string body = CppHelper.GetBody(source, match);

            // The names are either declared inside of the function or in a table before it
            Match localTable = TableRegex().Match(body);
            Match access = TableAccessRegex().Match(body);

            if (localTable.Success)
                _values[name] = ReadTable(localTable);
            else if (access.Success && tables.TryGetValue(access.Groups["table"].Value, out string[]? table))
                _values[name] = table;
            else
                continue;

            _enums[name] = match.Groups["type"].Value;
        }
    }

    private static string[] ReadTable(Match match) =>
    [
        .. StringRegex().Matches(match.Groups["values"].Value).Select(x => x.Groups["value"].Value)
    ];

    [GeneratedRegex(@"\benum(?: (?<name>\w+))? \{(?<members>[^}]*)\}(?: (?<typedef>\w+))?;")]
    private static partial Regex EnumRegex();

    [GeneratedRegex(@"\benum(?: \w+)? \{(?<members>[^}]*)\}")]
    private static partial Regex CommentedEnumRegex();

    [GeneratedRegex(@"^(?<name>\w+)[^/]*(?://(?<comment>.*))?$")]
    private static partial Regex ConstantRegex();

    [GeneratedRegex(@"^//\s*\w+\s*=\s*-?\d+")]
    private static partial Regex RemovedConstantRegex();

    [GeneratedRegex(@"const char\* (?<name>\w+)\[\] = \{(?<values>[^}]*)\};")]
    private static partial Regex TableRegex();

    [GeneratedRegex(@"\b(?<type>\w+) (?<name>\w+)\(const char\* \w+\)\s*\{")]
    private static partial Regex ParseFunctionRegex();

    [GeneratedRegex(@"strcmp\(\w+, (?<table>\w+)\[i\]\)")]
    private static partial Regex TableAccessRegex();

    [GeneratedRegex(@"""(?<value>[^""]*)""")]
    private static partial Regex StringRegex();

    #endregion
}