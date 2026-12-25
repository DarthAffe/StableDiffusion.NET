using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace StableDiffusion.NET.Generator;

public sealed class Upstream
{
    #region Constants

    internal const string VERSION_FILE = "upstream.json";

    #endregion

    #region Properties & Fields

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        IgnoreReadOnlyProperties = true
    };

    public required UpstreamVersion Version { get; init; }
    public required NativeApi Api { get; init; }
    public required IReadOnlyList<OptionSpec> Options { get; init; }
    public required ConfigReader Config { get; init; }
    public required OptionValueReader Values { get; init; }
    public required DocumentationReader Documentation { get; init; }

    #endregion

    #region Methods

    public static bool Exists(string directory) => File.Exists(Path.Combine(directory, VERSION_FILE));

    public static Upstream Load(string directory)
    {
        ConfigReader config = new(ReadFile(directory, "config.h"), ReadFile(directory, "config.cpp"));
        DocumentationReader documentation = new(ReadFile(directory, "c_api.md"));
        string options = ReadFile(directory, "options.cpp");

        return new Upstream
        {
            Version = JsonSerializer.Deserialize<UpstreamVersion>(ReadFile(directory, VERSION_FILE), JsonOptions) ?? throw new GeneratorException($"{VERSION_FILE} is empty."),
            Api = HeaderReader.Read(Path.Combine(directory, "stable-diffusion.h")),
            Options =
            [
                .. OptionReader.Read(options, config)
                    .Select(x => x with { Deprecation = documentation.GetDeprecation(x.Key) })
            ],
            Config = config,
            Values = new OptionValueReader([ReadFile(directory, "option_types.h"), ReadFile(directory, "stable-diffusion.h")], [ReadFile(directory, "option_types.cpp"), options]),
            Documentation = documentation
        };
    }

    // Most likely something the OptionReader didn't understand
    public IEnumerable<string> GetDocumentationMismatches()
    {
        foreach (OptionSpec option in Options)
        {
            if (!Documentation.Types.TryGetValue(option.Key, out string? documentedType)) continue;

            string type = option.Type.ToString().ToLowerInvariant();
            if (documentedType != type)
                yield return $"{option.Key} is documented as {documentedType}, but registered as {type}";
        }

        foreach (string key in Documentation.Types.Keys.Except(Options.Select(x => x.Key)))
            yield return $"{key} is documented, but not registered";
    }

    private static string ReadFile(string directory, string file) => File.ReadAllText(Path.Combine(directory, file)).ReplaceLineEndings("\n");

    #endregion
}