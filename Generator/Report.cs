using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace StableDiffusion.NET.Generator;

public static class Report
{
    #region Methods

    public static string Create(Upstream? previous, Upstream current, IReadOnlyCollection<string> warnings)
    {
        StringBuilder report = new();

        if (previous == null)
            report.AppendLine($"## stable-diffusion.cpp {current.Version.Tag}").AppendLine();
        else
        {
            report.AppendLine($"## stable-diffusion.cpp {previous.Version.Tag} -> {current.Version.Tag}").AppendLine();
            report.AppendLine($"https://github.com/leejet/stable-diffusion.cpp/compare/{previous.Version.ShortCommit}...{current.Version.ShortCommit}").AppendLine();
        }

        AppendSection(report, "Warnings", warnings);

        if (previous != null)
        {
            int length = report.Length;

            AppendOptions(report, previous, current);
            AppendEnumValues(report, previous, current);
            AppendNativeApi(report, previous.Api, current.Api);

            if (report.Length == length)
                report.AppendLine("No changes to the API.");
        }

        return report.ToString();
    }

    private static void AppendSection(StringBuilder report, string title, IEnumerable<string> lines)
    {
        string[] content = [.. lines];
        if (content.Length == 0) return;

        report.AppendLine($"### {title}").AppendLine();
        foreach (string line in content)
            report.AppendLine($"- {line}");
        report.AppendLine();
    }

    private static void AppendOptions(StringBuilder report, Upstream previous, Upstream current)
    {
        Dictionary<string, OptionSpec> previousOptions = previous.Options.ToDictionary(x => x.Key);
        HashSet<string> currentKeys = [.. current.Options.Select(x => x.Key)];

        List<string> changed = [];
        List<string> added = [];
        List<string> changedDefaults = [];
        foreach (OptionSpec option in current.Options)
        {
            string description = Describe(option);

            if (!previousOptions.TryGetValue(option.Key, out OptionSpec? previousOption))
            {
                added.Add(description);
                continue;
            }

            string previousDescription = Describe(previousOption);
            if (previousDescription != description)
                changed.Add($"{previousDescription} -> {description}");

            string? previousDefault = GetDefault(previous, previousOption);
            string? currentDefault = GetDefault(current, option);
            if (previousDefault != currentDefault)
                changedDefaults.Add($"`{option.Key}`: {previousDefault ?? "none"} -> {currentDefault ?? "none"}");
        }

        AppendSection(report, "Removed options (breaking)", previous.Options.Where(x => !currentKeys.Contains(x.Key)).Select(Describe));
        AppendSection(report, "Changed options", changed);
        AppendSection(report, "New options", added);
        AppendSection(report, "Deprecated options", GetNewDeprecations(previousOptions, current));
        AppendSection(report, "Changed defaults", changedDefaults);
    }

    private static IEnumerable<string> GetNewDeprecations(Dictionary<string, OptionSpec> previousOptions, Upstream current)
    {
        foreach (OptionSpec option in current.Options)
            if ((option.Deprecation != null) && (previousOptions.GetValueOrDefault(option.Key)?.Deprecation == null))
                yield return $"`{option.Key}`: {option.Deprecation}";
    }

    private static void AppendEnumValues(StringBuilder report, Upstream previous, Upstream current)
    {
        Dictionary<string, string[]> previousValues = GetEnumValues(previous);
        Dictionary<string, string[]> currentValues = GetEnumValues(current);

        AppendSection(report, "Removed enum-values (breaking)", GetAdditionalValues(currentValues, previousValues));
        AppendSection(report, "New enum-values", GetAdditionalValues(previousValues, currentValues));
    }

    private static void AppendNativeApi(StringBuilder report, NativeApi previous, NativeApi current)
    {
        Dictionary<string, string> previousApi = Describe(previous);
        Dictionary<string, string> currentApi = Describe(current);

        List<string> changed = [];
        List<string> added = [];
        foreach ((string name, string description) in currentApi)
        {
            if (!previousApi.TryGetValue(name, out string? previousDescription))
                added.Add($"`{description}`");
            else if (previousDescription != description)
                changed.Add($"`{previousDescription}` -> `{description}`");
        }

        AppendSection(report, "Removed native API (handwritten code might need changes)", previousApi.Where(x => !currentApi.ContainsKey(x.Key)).Select(x => $"`{x.Value}`"));
        AppendSection(report, "Changed native API (handwritten code might need changes)", changed);
        AppendSection(report, "New native API", added);
    }

    private static string? GetDefault(Upstream upstream, OptionSpec option) => option.ConfigPaths.Select(upstream.Config.GetDefault).FirstOrDefault();

    private static Dictionary<string, string[]> GetEnumValues(Upstream upstream)
    {
        Dictionary<string, string[]> result = [];

        foreach (OptionSpec option in upstream.Options)
        {
            if ((option.ParseFunction == null) || result.ContainsKey(option.ParseFunction)) continue;

            IReadOnlyList<string>? values = upstream.Values.GetValues(option.ParseFunction);
            if (values != null)
                result.Add(option.ParseFunction, [.. values]);
        }

        foreach (NativeEnum type in upstream.Api.Enums)
            result.Add(type.Name, [.. type.Members.Select(x => $"{x.Name} = {x.Value}")]);

        return result;
    }

    private static IEnumerable<string> GetAdditionalValues(Dictionary<string, string[]> before, Dictionary<string, string[]> after)
    {
        foreach ((string name, string[] values) in after)
        {
            string[] additional = [.. values.Except(before.GetValueOrDefault(name, []))];
            if (additional.Length > 0)
                yield return $"`{name}`: {string.Join(", ", additional.Select(x => $"`{x}`"))}";
        }
    }

    private static string Describe(OptionSpec option) => $"`{option.Key}` {option.TypeDescription} ({option.Operations.ToString().ToLowerInvariant()})";

    private static Dictionary<string, string> Describe(NativeApi api)
    {
        Dictionary<string, string> result = [];

        foreach (NativeFunction function in api.Functions)
            result.Add(function.Name, function.ToString());

        foreach (NativeDelegate type in api.Delegates)
            result.Add(type.Name, $"{type.ReturnType} (*{type.Name})({string.Join(", ", type.Parameters)})");

        foreach (NativeStruct type in api.Structs)
            result.Add(type.Name, Describe(type));

        foreach (NativeConstant constant in api.Constants)
            result.Add(constant.Name, $"#define {constant.Name} {constant.Value}");

        return result;
    }

    private static string Describe(NativeStruct type)
    {
        IEnumerable<string> fields = type.Fields.Select(x => $"{x.Type} {x.Name};");
        IEnumerable<string> nestedTypes = type.NestedTypes.Select(Describe);

        return $"{(type.IsUnion ? "union" : "struct")} {type.Name} {{ {string.Join(" ", fields.Concat(nestedTypes))} }}";
    }

    #endregion
}