using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace StableDiffusion.NET.Generator;

// Everything that isn't understood has to be an error, guessing would silently produce wrong bindings
public static partial class OptionReader
{
    #region Constants

    private const string REGISTRY_START = "static void add_context_specs";
    private const string REGISTRY_END = "static bool dgl_only_parameter";

    #endregion

    #region Methods

    public static IReadOnlyList<OptionSpec> Read(string source, ConfigReader config)
    {
        source = CppHelper.StripComments(source);

        int start = source.IndexOf(REGISTRY_START, StringComparison.Ordinal);
        int end = source.IndexOf(REGISTRY_END, StringComparison.Ordinal);
        if ((start < 0) || (end < start)) throw new GeneratorException("options.cpp: The option registry could not be located.");

        string registry = source[start..end];
        List<OptionSpec> specs = [];
        HashSet<string> functions = [];

        foreach (Match match in SpecFunctionRegex().Matches(registry))
        {
            string body = CppHelper.GetBody(registry, match);

            functions.Add(match.Groups["name"].Value);
            specs.AddRange(ReadGroupCalls(body, config));
            specs.AddRange(ReadParameterCalls(body));
        }

        ValidateFunctions(source, functions);
        ValidateKeys(registry, specs);

        return [.. specs.OrderBy(x => x.Key, StringComparer.Ordinal)];
    }

    // e.g. ctx.number("attn_scale", &sd::ContextConfig::attn_scale, 0, 1);
    private static List<OptionSpec> ReadGroupCalls(string body, ConfigReader config)
    {
        Dictionary<string, (Operations operations, string[] targets)> groups = [];
        foreach (Match match in GroupRegex().Matches(body))
        {
            string[] targets =
                [.. match.Groups["targets"].Value.Split(',').Select(x => x.Trim().Replace("config.", ""))];
            groups.Add(match.Groups["name"].Value, (ParseOperations(match.Groups["operations"].Value), targets));
        }

        List<OptionSpec> specs = [];
        foreach (Match match in GroupCallRegex().Matches(body))
        {
            if (!groups.TryGetValue(match.Groups["group"].Value, out (Operations operations, string[] targets) group))
                throw new GeneratorException($"options.cpp: Unknown parameter-group in '{match.Value}'.");

            string method = match.Groups["method"].Value;
            List<string> arguments = CppHelper.SplitArguments(body, match);
            string key = arguments[0].Trim('"');
            string field = GetFieldName(arguments[1], key);

            OptionSpec spec = new()
            {
                Key = key,
                Type = method == "array" ? GetArrayType(config, $"{group.targets[0]}.{field}", key) : GetType(method, key),
                Operations = match.Groups["operations"].Success ? ParseOperations(match.Groups["operations"].Value) : group.operations,
                IsVideoTensor = method == "frames",
                ConfigPaths = [.. group.targets.Select(x => $"{x}.{field}")]
            };

            if (method is "integer" or "number")
                spec = AddRange(spec, arguments.ElementAtOrDefault(2), arguments.ElementAtOrDefault(3));
            else if (method == "choice")
                spec = spec with { ParseFunction = arguments[2], AllowAuto = arguments.ElementAtOrDefault(4) == "true" };

            specs.Add(spec);
        }

        return specs;
    }

    // e.g. integer_parameter("fps", Video, [](const int64_t& value, sd::OptConfig& config) { ... }, 1, INT32_MAX)
    private static List<OptionSpec> ReadParameterCalls(string body)
    {
        List<OptionSpec> specs = [];
        foreach (Match match in ParameterCallRegex().Matches(body))
        {
            List<string> arguments = CppHelper.SplitArguments(body, match);
            string key = arguments[0].Trim('"');
            arguments.RemoveAt(0);

            OptionType type;
            switch (match.Groups["function"].Value)
            {
                case "integer_parameter":
                    type = OptionType.Int;
                    break;

                case "float_parameter":
                    type = OptionType.Float;
                    break;

                default:
                    if (!Enum.TryParse(arguments[0].Replace("ParamType::", ""), out type)) throw new GeneratorException($"options.cpp: Unknown type '{arguments[0]}' for key '{key}'.");
                    arguments.RemoveAt(0);
                    break;
            }

            OptionSpec spec = new()
            {
                Key = key,
                Type = type,
                Operations = ParseOperations(arguments[0]),
                ConfigPaths = [.. AssignmentRegex().Matches(arguments[1]).Select(x => x.Groups["path"].Value)]
            };

            if (type is OptionType.Int or OptionType.Float)
                spec = AddRange(spec, arguments.ElementAtOrDefault(2), arguments.ElementAtOrDefault(3));

            specs.Add(spec);
        }

        return specs;
    }

    private static OptionType GetType(string method, string key)
        => method switch
        {
            "boolean" => OptionType.Bool,
            "integer" => OptionType.Int,
            "number" => OptionType.Float,
            "string" => OptionType.String,
            "choice" => OptionType.String,
            "image" => OptionType.Tensor,
            "frames" => OptionType.Tensor,
            _ => throw new GeneratorException($"options.cpp: Unknown registration '{method}' for key '{key}'.")
        };

    private static OptionType GetArrayType(ConfigReader config, string path, string key)
    {
        string type = config.GetFieldType(path) ?? throw new GeneratorException($"config.h: Field '{path}' for key '{key}' not found.");

        return type switch
        {
            "float" => OptionType.Floats,
            "int" => OptionType.Ints,
            "sd::Image" => OptionType.Tensors,
            "sd::Audio" => OptionType.Audios,
            "sd::ReferenceVideo" => OptionType.Videos,
            "sd_lora_t" => OptionType.Loras,
            "sd_embedding_t" => OptionType.Embeddings,
            _ => throw new GeneratorException($"options.cpp: Unknown array-element '{type}' for key '{key}'.")
        };
    }

    private static OptionSpec AddRange(OptionSpec spec, string? min, string? max)
        => spec with
        {
            Min = ParseLimit(min, spec.Key),
            Max = ParseLimit(max, spec.Key),
            Is64Bit = (spec.Type == OptionType.Int) && (max == null)
        };

    private static string? ParseLimit(string? limit, string key)
    {
        switch (limit)
        {
            case null:
            case "INT32_MIN":
            case "INT32_MAX":
            case "INT64_MIN":
            case "INT64_MAX":
            case "std::numeric_limits<float>::max()":
            case "-std::numeric_limits<float>::max()":
                return null;

            case "std::numeric_limits<float>::min()":
                return ">0";
        }

        if (!NumberRegex().IsMatch(limit)) throw new GeneratorException($"options.cpp: Unknown limit '{limit}' for key '{key}'.");

        return limit.TrimEnd('f');
    }

    private static Operations ParseOperations(string text)
    {
        Operations operations = Operations.None;
        foreach (string name in text.Split('|', StringSplitOptions.TrimEntries))
        {
            if (!Enum.TryParse(name, out Operations operation)) throw new GeneratorException($"options.cpp: Unknown operation '{name}'.");

            operations |= operation;
        }

        return operations;
    }

    private static string GetFieldName(string argument, string key)
    {
        Match match = FieldRegex().Match(argument);
        if (!match.Success) throw new GeneratorException($"options.cpp: Unknown field '{argument}' for key '{key}'.");

        return match.Groups["name"].Value;
    }

    private static void ValidateFunctions(string source, HashSet<string> functions)
    {
        string[] used = [.. SpecFunctionCallRegex().Matches(source).Select(x => x.Groups["name"].Value).Distinct()];

        if (used.Length == 0) throw new GeneratorException("options.cpp: No registration-functions are used.");
        if (!functions.SetEquals(used)) throw new GeneratorException($"options.cpp: Found registrations in [{string.Join(", ", functions)}], but [{string.Join(", ", used)}] are used.");
    }

    private static void ValidateKeys(string registry, List<OptionSpec> specs)
    {
        string[] missing =
        [
            .. KeyCandidateRegex().Matches(registry).Select(x => x.Groups["key"].Value).Except(specs.Select(x => x.Key))
        ];
        if (missing.Length > 0) throw new GeneratorException($"options.cpp: Unable to read the registration of: {string.Join(", ", missing)}");

        string[] duplicates = [.. specs.GroupBy(x => x.Key).Where(x => x.Count() > 1).Select(x => x.Key)];
        if (duplicates.Length > 0) throw new GeneratorException($"options.cpp: Keys are registered multiple times: {string.Join(", ", duplicates)}");
    }

    [GeneratedRegex(@"static void (?<name>add_\w+)\(std::vector<ParamSpec>& specs\)\s*\{")]
    private static partial Regex SpecFunctionRegex();

    [GeneratedRegex(@"^\s*(?<name>add_\w+)\(specs\);", RegexOptions.Multiline)]
    private static partial Regex SpecFunctionCallRegex();

    [GeneratedRegex(@"ParamGroup (?<name>\w+)\(specs, (?<operations>[^,]+), \[\]\(sd::OptConfig& config\) \{ return std::tie\((?<targets>[^)]*)\); \}\);")]
    private static partial Regex GroupRegex();

    [GeneratedRegex(@"\b(?<group>\w+)(?:\.for_operations\((?<operations>[^)]*)\))?\.(?<method>\w+)\((?=\s*"")")]
    private static partial Regex GroupCallRegex();

    [GeneratedRegex(@"\b(?<function>parameter|integer_parameter|float_parameter)(?:<[^>]+>+)?\((?=\s*"")")]
    private static partial Regex ParameterCallRegex();

    // 'value ? A : B' belongs to an alias of another option
    [GeneratedRegex(@"\bconfig\.(?<path>[\w.]+) = (?!value \?)")]
    private static partial Regex AssignmentRegex();

    [GeneratedRegex(@"^&sd::\w+::(?<name>\w+)$")]
    private static partial Regex FieldRegex();

    [GeneratedRegex(@"\(\s*""(?<key>[^""]+)""")]
    private static partial Regex KeyCandidateRegex();

    [GeneratedRegex(@"^-?\d+(\.\d+)?f?$")]
    private static partial Regex NumberRegex();

    #endregion
}