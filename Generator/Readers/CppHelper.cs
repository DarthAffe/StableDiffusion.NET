using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace StableDiffusion.NET.Generator;

internal static class CppHelper
{
    public static string StripComments(string text)
    {
        StringBuilder result = new(text.Length);

        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is '"' or '\'')
            {
                int end = SkipLiteral(text, i);
                result.Append(text, i, (end - i) + 1);
                i = end;
            }
            else if (IsAt(text, i, "//"))
            {
                int end = text.IndexOf('\n', i);
                if (end < 0) break;

                result.Append('\n');
                i = end;
            }
            else if (IsAt(text, i, "/*"))
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (end < 0) break;

                i = end + 1;
            }
            else
                result.Append(text[i]);
        }

        return result.ToString();
    }

    // The match has to end with the opening bracket
    public static string GetBody(string text, Match match)
    {
        int open = GetOpeningBracket(match);

        return text[(open + 1)..FindClosingBracket(text, open)];
    }

    public static List<string> SplitArguments(string text, Match match) => SplitArguments(text, GetOpeningBracket(match));

    public static List<string> SplitArguments(string text, int open)
    {
        int close = FindClosingBracket(text, open);
        int start = open + 1;

        List<string> arguments = [];
        for (int i = start; i < close; i++)
        {
            switch (text[i])
            {
                case '"' or '\'':
                    i = SkipLiteral(text, i);
                    break;

                case '(' or '{' or '[':
                    i = FindClosingBracket(text, i);
                    break;

                case ',':
                    arguments.Add(text[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }

        arguments.Add(text[start..close].Trim());

        return [.. arguments.Where(x => x.Length > 0)];
    }

    private static int GetOpeningBracket(Match match) => (match.Index + match.Length) - 1;

    private static int FindClosingBracket(string text, int open)
    {
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '"' or '\'':
                    i = SkipLiteral(text, i);
                    break;

                case '(' or '{' or '[':
                    depth++;
                    break;

                case ')' or '}' or ']':
                    depth--;
                    if (depth == 0) return i;
                    break;
            }
        }

        throw new GeneratorException($"Unbalanced brackets starting at '{GetExcerpt(text, open)}'.");
    }

    private static int SkipLiteral(string text, int start)
    {
        for (int i = start + 1; i < text.Length; i++)
        {
            if (text[i] == '\\')
                i++;
            else if (text[i] == text[start])
                return i;
        }

        throw new GeneratorException($"Unterminated literal starting at '{GetExcerpt(text, start)}'.");
    }

    private static bool IsAt(string text, int index, string value) => string.CompareOrdinal(text, index, value, 0, value.Length) == 0;

    private static string GetExcerpt(string text, int position) => text.Substring(position, Math.Min(80, text.Length - position)).ReplaceLineEndings(" ");
}