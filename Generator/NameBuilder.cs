using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace StableDiffusion.NET.Generator;

// Changing a rule renames existing members and is therefore a breaking change
public sealed partial class NameBuilder(Mapping mapping)
{
    #region Methods

    // sample_method -> SampleMethod, n_threads -> ThreadCount, q4_0 -> Q4_0
    public string ToName(string nativeName)
    {
        if (mapping.Names.TryGetValue(nativeName, out string? name)) return name;

        List<string> words = [.. SeparatorRegex().Split(nativeName).Where(x => x.Length > 0)];

        int countIndex = words.IndexOf("n");
        if ((countIndex >= 0) && (countIndex < (words.Count - 1)))
        {
            words.RemoveAt(countIndex);
            words[^1] = ToSingular(words[^1]);
            words.Add("count");
        }

        StringBuilder result = new();
        foreach (string word in words.Select(ToWord))
        {
            // 4_0 and 40 are not the same
            if ((result.Length > 0) && char.IsDigit(result[^1]) && char.IsDigit(word[0]))
                result.Append('_');

            result.Append(word);
        }

        return result.ToString();
    }

    // sd_cache_mode_t -> CacheMode
    public string ToTypeName(string nativeName)
    {
        if (mapping.Names.TryGetValue(nativeName, out string? name)) return name;

        if (nativeName.StartsWith("sd_", StringComparison.Ordinal))
            nativeName = nativeName["sd_".Length..];

        if (nativeName.EndsWith("_t", StringComparison.Ordinal))
            nativeName = nativeName[..^"_t".Length];

        return ToName(nativeName);
    }

    public string ToMemberName(string nativeName)
    {
        string name = ToName(nativeName);

        return char.IsDigit(name[0]) ? $"_{name}" : name;
    }

    public static string ToSingular(string name)
    {
        if (name.EndsWith("ies", StringComparison.Ordinal)) return $"{name[..^3]}y";

        return name.EndsWith('s') ? name[..^1] : name;
    }

    private string ToWord(string word)
    {
        word = word.Replace('+', 'p').ToLowerInvariant();
        if (mapping.Words.TryGetValue(word, out string? mapped)) return mapped;

        // dpmpp2m -> Dpmpp2M
        word = LetterAfterDigitRegex().Replace(word, x => x.Value.ToUpperInvariant());

        return char.ToUpperInvariant(word[0]) + word[1..];
    }

    // '+' is part of some names: dpm++2m
    [GeneratedRegex(@"[^\w+]+|_+")]
    private static partial Regex SeparatorRegex();

    [GeneratedRegex(@"(?<=\d)[a-z](?![a-z])|(?<=\d)[a-z](?=v\d)")]
    private static partial Regex LetterAfterDigitRegex();

    #endregion
}