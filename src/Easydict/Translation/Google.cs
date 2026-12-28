// Adapted from GoogleService+Requests.swift and GoogleService+Translate.swift in tisfeng/Easydict.
// Copyright © 2025–2026 izual and contributors. GPL-3.0.
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Easydict.Translation;

public static partial class Translator
{
    private const string GoogleUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private static async Task<TranslationResult> QueryGoogleAsync(
        string text, string from, string to, CancellationToken token)
    {
        var fromCode = GoogleLanguage(from);
        var toCode = GoogleLanguage(to);
        var fromChinese = fromCode == "zh-CN";
        var chunks = SplitUtf8(text, 1500);
        var singleWord = chunks.Count == 1 && text.Length <= 64 &&
            text.AsSpan().IndexOfAny("\n\r\t@?！。？!:：/\\，,") < 0;

        if (chunks.Count == 1)
        {
            var json = await RequestGoogleAsync(text, fromCode, toCode, singleWord, token).ConfigureAwait(false);
            return ParseGoogleResponse(json, text, singleWord, fromChinese);
        }

        var result = new StringBuilder();
        foreach (var part in chunks)
        {
            var input = part.Trim();
            if (input.Length == 0) continue;
            var json = await RequestGoogleAsync(input, fromCode, toCode, includeDict: false, token).ConfigureAwait(false);
            var chunkResult = ParseGoogleResponse(json, input, allowDict: false, fromChinese);
            if (result.Length > 0 && fromChinese && result[^1] != '\n') result.Append(' ');
            result.Append(chunkResult.Text);
            if (part.EndsWith('\n')) result.Append('\n');
        }
        var final = result.ToString().Trim();
        return final.Length > 0 ? new TranslationResult(final) : throw new InvalidOperationException("未找到翻译结果");
    }

    private static string GoogleLanguage(string code) =>
        code.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh-CN" :
        code.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" :
        throw new InvalidOperationException("Google 翻译仅支持中英互译");

    private static async Task<string> RequestGoogleAsync(
        string text, string fromCode, string toCode, bool includeDict, CancellationToken token)
    {
        var dictParam = includeDict ? "&dt=bd" : "";
        var url = "https://translate.googleapis.com/translate_a/single" +
                  $"?client=gtx&sl={fromCode}&tl={toCode}&dt=t{dictParam}&dj=1&ie=UTF-8&q={Uri.EscapeDataString(text)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", GoogleUserAgent);
        using var response = await Client.SendAsync(request, token).ConfigureAwait(false);
        CheckResponse(response);
        return await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
    }

    internal static TranslationResult ParseGoogleResponse(string json, string sourceText, bool allowDict, bool fromChinese)
    {
        if (JsonNode.Parse(json) is not JsonObject root)
            throw new InvalidOperationException("无法解析翻译结果");

        var translated = new StringBuilder();
        if (root["sentences"] is JsonArray sentences)
        {
            foreach (var item in sentences)
            {
                if (item is JsonObject obj && obj["trans"]?.GetValue<string>() is { Length: > 0 } part)
                    translated.Append(part);
            }
        }

        if (allowDict && root["dict"] is JsonArray dict && dict.Count > 0)
        {
            var lines = new List<string>();
            string separator = fromChinese ? "; " : "；";
            foreach (var item in dict)
            {
                if (item is not JsonObject group || group["terms"] is not JsonArray terms) continue;
                var pos = FormatGooglePos(group["pos"]?.GetValue<string>());
                var meanings = new List<string>();
                foreach (var term in terms)
                {
                    var value = term?.GetValue<string>()?.Trim();
                    if (!string.IsNullOrEmpty(value) && meanings.Count < 6 && !meanings.Contains(value))
                        meanings.Add(value);
                }
                if (meanings.Count > 0)
                    lines.Add(string.IsNullOrEmpty(pos)
                        ? string.Join(separator, meanings)
                        : $"{pos} {string.Join(separator, meanings)}");
            }
            if (lines.Count > 0)
                return new TranslationResult(string.Join("\n", lines), Headword: sourceText);
        }

        var text = translated.ToString().Trim();
        if (text.Length == 0) throw new InvalidOperationException("未找到翻译结果");
        return new TranslationResult(text);
    }

    private static string FormatGooglePos(string? raw) => (raw ?? "").Trim().ToLowerInvariant() switch
    {
        "noun" => "n.",
        "verb" => "v.",
        "adjective" => "adj.",
        "adverb" => "adv.",
        "pronoun" => "pron.",
        "preposition" => "prep.",
        "conjunction" => "conj.",
        "interjection" => "int.",
        "abbreviation" => "abbr.",
        "exclamation" => "excl.",
        "article" => "art.",
        { Length: > 0 } other => other,
        _ => ""
    };

    private static List<string> SplitUtf8(string text, int maxBytes)
    {
        var list = new List<string>();
        int start = 0;
        while (start < text.Length)
        {
            int end = start, size = 0, paragraph = 0, sentence = 0, space = 0;
            while (end < text.Length)
            {
                if (!Rune.TryGetRuneAt(text, end, out var rune)) rune = Rune.ReplacementChar;
                if ((size += rune.Utf8SequenceLength) > maxBytes) break;
                end += rune.Utf16SequenceLength;
                if (rune.Value == '\n') paragraph = end;
                else if (rune.Value is '。' or '！' or '？' or '!' or '?' ||
                         (rune.Value == '.' && end < text.Length && char.IsWhiteSpace(text[end]))) sentence = end;
                else if (Rune.IsWhiteSpace(rune)) space = end;
            }
            if (end < text.Length)
                end = paragraph > start ? paragraph : sentence > start ? sentence : space > start ? space : end;
            list.Add(text[start..end]);
            start = end;
        }
        return list;
    }
}
