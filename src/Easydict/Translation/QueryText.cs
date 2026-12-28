// Adapted from String+HandleInputText.swift, String+Split.swift, String+Quotes.swift and
// String+Punctuation.swift in tisfeng/Easydict.
// Copyright © 2023–2026 izual and contributors. GPL-3.0.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Easydict.Preferences;

namespace Easydict.Translation;

public static partial class QueryText
{
    private static readonly (string Open, string Close)[] QuotePairs =
    [
        ("\"", "\""), ("'", "'"), ("`", "`"),
        ("“", "”"), ("‘", "’"), ("«", "»"), ("‹", "›"),
        ("「", "」"), ("『", "』"), ("《", "》"), ("〈", "〉"),
        ("﹁", "﹂"), ("﹃", "﹄")
    ];

    private const string EndPunctuation = ".。?？!！;:：…";

    [GeneratedRegex(@"^\s*(//+|#+|\*+)", RegexOptions.NonBacktracking)]
    private static partial Regex CommentPrefix();

    [GeneratedRegex(@"/\*+(.*?)\*+/", RegexOptions.Singleline)]
    private static partial Regex InlineCommentBlock();

    public static string Process(string text, Settings settings)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var value = text.Trim();

        if (settings.AutoSplitWords)
            value = SegmentWords(value);

        if (settings.RemoveCodeComments)
            value = RemoveCommentSymbols(value);

        if (settings.ReplaceNewlineWithSpace)
            value = value.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');

        return value.Trim();
    }

    internal static string SegmentWords(string text)
    {
        if (text.Length == 0 || text.Any(char.IsWhiteSpace)) return text;

        var unquoted = TryRemoveQuotes(text);
        if (unquoted != text) return unquoted;

        var snake = text.Replace('_', ' ');
        var camel = SplitCamelCase(snake);
        var parts = camel.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? text : string.Join(' ', parts);
    }

    private static string TryRemoveQuotes(string text)
    {
        foreach (var (open, close) in QuotePairs)
        {
            if (text.Length > open.Length + close.Length &&
                text.StartsWith(open, StringComparison.Ordinal) &&
                text.EndsWith(close, StringComparison.Ordinal))
                return text[open.Length..^close.Length];
        }
        return text;
    }

    private static string SplitCamelCase(string text)
    {
        var output = new StringBuilder(text.Length + 8);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsUpper(c) && i > 0)
            {
                char prev = text[i - 1];
                if (char.IsLower(prev) || (i + 1 < text.Length && char.IsLower(text[i + 1]) && char.IsUpper(prev)))
                    output.Append(' ');
            }
            output.Append(c);
        }
        return output.ToString();
    }

    internal static string RemoveCommentSymbols(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (lines.Length > 0 && lines.All(line => CommentPrefix().IsMatch(line)))
            return StripAndJoinCommentLines(lines);

        return InlineCommentBlock().Replace(text, match =>
        {
            var inner = match.Groups[1].Value.Trim(' ', '\t');
            var innerLines = inner.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            return StripAndJoinCommentLines(innerLines);
        });
    }

    private static string StripAndJoinCommentLines(string[] lines)
    {
        if (lines.Length == 0) return "";
        int maxWidth = lines.Max(DisplayWidth);
        if (maxWidth == 0) return string.Join('\n', lines);

        var joined = new StringBuilder();
        bool cjk = IsChineseDominant(lines);
        int threshold = cjk ? 4 : 15;

        for (int i = 0; i < lines.Length; i++)
        {
            var stripped = CommentPrefix().Replace(lines[i], "");
            if (i == 0)
            {
                joined.Append(stripped);
                continue;
            }

            var prev = lines[i - 1].TrimEnd();
            bool prevLong = maxWidth - DisplayWidth(lines[i - 1]) <= threshold;
            bool prevEndsSentence = prev.Length > 0 && EndPunctuation.Contains(prev[^1]);
            var trimmed = stripped.TrimStart(' ', '\t');

            if (trimmed.Length > 0 && prevLong && !prevEndsSentence)
            {
                if (!cjk && joined.Length > 0 && !char.IsWhiteSpace(joined[^1])) joined.Append(' ');
                joined.Append(trimmed);
            }
            else
            {
                joined.Append('\n').Append(stripped);
            }
        }
        return joined.ToString();
    }

    private static int DisplayWidth(string line)
    {
        int width = 0;
        foreach (char c in line)
            width += c >= 0x2E80 ? 2 : 1;
        return width;
    }

    private static bool IsChineseDominant(string[] lines)
    {
        int cjk = 0, latin = 0;
        foreach (var line in lines)
        {
            foreach (char c in line)
            {
                if (c is >= '\u4E00' and <= '\u9FFF') cjk++;
                else if (char.IsAsciiLetter(c)) latin++;
            }
        }
        return cjk > 0 && cjk >= latin;
    }
}
