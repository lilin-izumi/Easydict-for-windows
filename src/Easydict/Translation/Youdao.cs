using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Easydict.Translation;

public static partial class Translator
{
    // Request only English–Chinese and Chinese–English entries. No app credentials are sent.
    private static readonly string Dictionaries = Uri.EscapeDataString("""{"count":1,"dicts":[["ec","ce"]]}""");

    private static async Task<TranslationResult> QueryYoudaoAsync(
        string text, string from, string to, CancellationToken token)
    {
        var fromChinese = from.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        var english = fromChinese ? to : from;
        if (!english.StartsWith("en", StringComparison.OrdinalIgnoreCase) ||
            !(fromChinese || to.StartsWith("zh", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("有道词典仅支持中英互译");

        // Only short word-like selections need the GET dictionary endpoint.
        // Route passages and URLs directly to the POST form.
        if (text.Length <= 64 && text.AsSpan().IndexOfAny("\n\r\t@?！。？!:：/\\，,") < 0)
        {
            var entry = await LookupAsync(text, fromChinese, token).ConfigureAwait(false);
            if (entry != null) return entry;
        }

        var result = new StringBuilder();
        foreach (var part in SplitYoudaoText(text))
        {
            var input = part.Trim();
            if (input.Length == 0) continue;
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["inputtext"] = input,
                ["type"] = fromChinese ? "ZH_CN2EN" : "EN2ZH_CN"
            });
            using var response = await Client.PostAsync("https://m.youdao.com/translate", form, token)
                .ConfigureAwait(false);
            CheckResponse(response);
            // The form advertises charset=UTF8, which HttpContent cannot resolve on .NET.
            var bytes = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
            var page = Encoding.UTF8.GetString(bytes);
            var translation = ParseYoudaoPage(page);
            if (result.Length > 0 && fromChinese && result[^1] != '\n') result.Append(' ');
            result.Append(translation);
            if (part.EndsWith('\n')) result.Append('\n');
        }
        return new TranslationResult(result.ToString().Trim());
    }

    private static async Task<TranslationResult?> LookupAsync(string text, bool fromChinese, CancellationToken token)
    {
        // An unavailable dictionary should not block a general translation.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var uri = $"https://dict.youdao.com/jsonapi?q={Uri.EscapeDataString(text)}&dicts={Dictionaries}";
            var json = await Client.GetStringAsync(uri, deadline.Token).ConfigureAwait(false);
            return ParseYoudaoDictionary(json, text, fromChinese);
        }
        catch (Exception e) when (e is JsonException or HttpRequestException or IOException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            return null;
        }
    }

    // Mirrors QueryResult+Youdao.swift using the public JSON dictionary's nested tr/l/i format.
    internal static TranslationResult? ParseYoudaoDictionary(string json, string text, bool fromChinese)
    {
        if (JsonNode.Parse(json) is not JsonObject root ||
            root[fromChinese ? "ce" : "ec"] is not JsonObject section ||
            section["word"] is not JsonArray { Count: > 0 } words ||
            words[0] is not JsonObject word || word["trs"] is not JsonArray senses) return null;

        var lines = new List<string>();
        foreach (var sense in senses)
        {
            if (sense is not JsonObject entry || entry["tr"] is not JsonArray translations) continue;
            foreach (var tr in translations)
            {
                if (tr is not JsonObject item || item["l"] is not JsonObject detail ||
                    detail["i"] is not JsonArray fragments) continue;
                var line = new StringBuilder();
                foreach (var fragment in fragments)
                    line.Append(fragment is JsonObject link ? link["#text"]?.ToString() : fragment?.ToString());
                var meaning = line.ToString().Trim();
                if (meaning.Length > 0 && !lines.Contains(meaning)) lines.Add(meaning);
            }
        }
        if (lines.Count == 0) return null;
        var phonetics = new List<string>();
        if (fromChinese)
        {
            if (word["phone"]?.ToString() is { Length: > 0 } pinyin) phonetics.Add(pinyin);
        }
        else
        {
            if (word["ukphone"]?.ToString() is { Length: > 0 } uk) phonetics.Add($"英 /{uk}/");
            if (word["usphone"]?.ToString() is { Length: > 0 } us) phonetics.Add($"美 /{us}/");
        }
        return new TranslationResult(string.Join("\n", lines),
            phonetics.Count == 0 ? null : string.Join(TranslationResult.PhoneticSeparator, phonetics), text);
    }

    // The mobile form silently cuts off long input. Stay within 600 UTF-8 bytes,
    // preferring a paragraph, sentence or word boundary and never splitting a surrogate pair.
    internal static IEnumerable<string> SplitYoudaoText(string text)
    {
        int start = 0;
        while (start < text.Length)
        {
            int end = start, size = 0, paragraph = 0, sentence = 0, space = 0;
            while (end < text.Length)
            {
                if (!Rune.TryGetRuneAt(text, end, out var rune)) rune = Rune.ReplacementChar;
                if ((size += rune.Utf8SequenceLength) > 600) break;
                end += rune.Utf16SequenceLength;
                if (rune.Value == '\n') paragraph = end;
                else if (rune.Value is '。' or '！' or '？' or '!' or '?' ||
                         (rune.Value == '.' && end < text.Length && char.IsWhiteSpace(text[end]))) sentence = end;
                else if (Rune.IsWhiteSpace(rune)) space = end;
            }
            if (end < text.Length)
                end = paragraph > start ? paragraph : sentence > start ? sentence : space > start ? space : end;
            yield return text[start..end];
            start = end;
        }
    }

    // Extract only the translated lines, never the form's echoed source or the surrounding page.
    [GeneratedRegex("""<ul\s+id=["']translateResult["'][^>]*>(.*?)</ul>""",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex TranslationList();

    [GeneratedRegex(@"<li\b[^>]*>(.*?)</li>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex TranslationLine();

    internal static string ParseYoudaoPage(string page)
    {
        var list = TranslationList().Match(page).Groups[1].Value;
        var lines = new List<string>();
        foreach (Match item in TranslationLine().Matches(list))
        {
            var content = Regex.Replace(item.Groups[1].Value, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            var line = WebUtility.HtmlDecode(Regex.Replace(content, "<[^>]*>", "", RegexOptions.NonBacktracking)).Trim();
            if (line.Length > 0) lines.Add(line);
        }
        return lines.Count > 0 ? string.Join("\n", lines) : throw new InvalidOperationException("未找到翻译结果");
    }
}
