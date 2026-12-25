using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace StableDiffusion.NET.Generator;

public sealed partial class DocumentationReader
{
    #region Properties & Fields

    private readonly Dictionary<string, string> _types = [];
    public IReadOnlyDictionary<string, string> Types => _types;

    private readonly Dictionary<string, string> _deprecations = [];

    #endregion

    #region Constructors

    public DocumentationReader(string markdown)
    {
        foreach (Match match in RowRegex().Matches(markdown))
        {
            Match deprecation = DeprecationRegex().Match(match.Groups["notes"].Value);

            foreach (Match key in KeyRegex().Matches(match.Groups["keys"].Value))
            {
                _types[key.Groups["key"].Value] = match.Groups["type"].Value;

                if (deprecation.Success)
                    _deprecations[key.Groups["key"].Value] = deprecation.Groups["text"].Value.Replace('`', '\'').TrimEnd('.');
            }
        }
    }

    #endregion

    #region Methods

    public string? GetDeprecation(string key) => _deprecations.GetValueOrDefault(key);

    [GeneratedRegex(@"^\| (?<keys>`[a-z][^|]*) \| `(?<type>\w+)` \| (?<notes>[^|]*) \|\s*$", RegexOptions.Multiline)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"`(?<key>[a-z0-9_.]+)`")]
    private static partial Regex KeyRegex();

    // Only at the start of a sentence, other options might mention what they replace
    [GeneratedRegex(@"(?:^|\. )(?<text>[Dd]eprecated\b.*)$")]
    private static partial Regex DeprecationRegex();

    #endregion
}