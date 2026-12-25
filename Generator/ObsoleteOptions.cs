using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StableDiffusion.NET.Generator;

// Removed options stay part of the API as [Obsolete] until obsolete.json is cleared for the next major version
public static class ObsoleteOptions
{
    #region Properties & Fields

    private static readonly JsonSerializerOptions JSON_OPTIONS = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        IgnoreReadOnlyProperties = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    #endregion

    #region Methods

    public static IReadOnlyList<OptionSpec> Load(string path)
    {
        if (!File.Exists(path)) return [];

        return JsonSerializer.Deserialize<List<OptionSpec>>(File.ReadAllText(path), JSON_OPTIONS) ?? [];
    }

    public static void Save(string path, IReadOnlyList<OptionSpec> options) => File.WriteAllText(path, JsonSerializer.Serialize(options, JSON_OPTIONS));

    public static IReadOnlyList<OptionSpec> Update(IReadOnlyList<OptionSpec> obsolete, Upstream previous, Upstream current)
    {
        HashSet<string> knownKeys = [.. current.Options.Select(x => x.Key)];
        List<OptionSpec> result = [];

        foreach (OptionSpec option in obsolete)
            if (knownKeys.Add(option.Key))
                result.Add(option);

        foreach (OptionSpec option in previous.Options)
            if ((option.Operations != Operations.Upscale) && knownKeys.Add(option.Key))
                result.Add(option with { Deprecation = null, RemovedIn = current.Version.Tag, ConfigPaths = [], Min = null, Max = null });

        // The values might not exist anymore, a string is all that's needed to fail
        for (int i = 0; i < result.Count; i++)
        {
            string? parseFunction = result[i].ParseFunction;
            if ((parseFunction != null) && (current.Values.GetValues(parseFunction) == null))
                result[i] = result[i] with { ParseFunction = null };
        }

        return [.. result.OrderBy(x => x.Key, StringComparer.Ordinal)];
    }

    #endregion
}