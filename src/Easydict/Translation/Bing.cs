// Adapted from BingClient.swift, BingConfig.swift, BingConfigParser.swift and BingService+Translate.swift in tisfeng/Easydict.
// Copyright © 2025–2026 izual and contributors. GPL-3.0.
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
    private const string BingUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private sealed record BingSession(string Host, string Ig, string Iid, string Key, string Token, long ExpiresAtMs);
    private static readonly SemaphoreSlim BingLock = new(1, 1);
    private static BingSession? _bingSession;

    private static async Task<TranslationResult> QueryBingAsync(
        string text, string from, string to, CancellationToken token)
    {
        var fromCode = BingLanguage(from);
        var toCode = BingLanguage(to);
        var fromChinese = fromCode == "zh-Hans";
        var chunks = SplitChars(text, 900);
        var singleWord = chunks.Count == 1 && text.Length <= 64 &&
            text.AsSpan().IndexOfAny("\n\r\t@?！。？!:：/\\，,") < 0;

        var session = await GetBingSessionAsync(forceRefresh: false, token).ConfigureAwait(false);
        var result = new StringBuilder();
        foreach (var part in chunks)
        {
            var input = part.Trim();
            if (input.Length == 0) continue;
            var (translated, expired) = await PostBingTranslateAsync(session, input, fromCode, toCode, token)
                .ConfigureAwait(false);
            if (expired)
            {
                session = await GetBingSessionAsync(forceRefresh: true, token).ConfigureAwait(false);
                (translated, expired) = await PostBingTranslateAsync(session, input, fromCode, toCode, token)
                    .ConfigureAwait(false);
                if (expired) throw new InvalidOperationException("Bing 翻译会话已失效，请重试");
            }
            if (string.IsNullOrWhiteSpace(translated)) throw new InvalidOperationException("未找到翻译结果");
            if (result.Length > 0 && fromChinese && result[^1] != '\n') result.Append(' ');
            result.Append(translated.Trim());
            if (part.EndsWith('\n')) result.Append('\n');
        }

        var final = result.ToString().Trim();
        if (final.Length == 0) throw new InvalidOperationException("未找到翻译结果");

        if (singleWord)
        {
            var dict = await LookupBingAsync(session, text, fromCode, toCode, fromChinese, token).ConfigureAwait(false);
            if (dict != null) return new TranslationResult(dict, Headword: text);
        }

        return new TranslationResult(final);
    }

    private static string BingLanguage(string code) =>
        code.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh-Hans" :
        code.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" :
        throw new InvalidOperationException("Bing 翻译仅支持中英互译");

    private static async Task<BingSession> GetBingSessionAsync(bool forceRefresh, CancellationToken token)
    {
        var cached = _bingSession;
        if (!forceRefresh && cached != null && Environment.TickCount64 < cached.ExpiresAtMs) return cached;

        await BingLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (!forceRefresh && _bingSession != null && Environment.TickCount64 < _bingSession.ExpiresAtMs)
                return _bingSession;
            if (forceRefresh) _bingSession = null;

            var (host, html) = await FetchBingTranslatorPageAsync(token).ConfigureAwait(false);
            var (ig, iid, key, authToken, lifetimeMs) = ParseBingConfig(html);
            var session = new BingSession(host, ig, iid, key, authToken,
                Environment.TickCount64 + Math.Max(60_000, lifetimeMs / 2));
            _bingSession = session;
            return session;
        }
        finally
        {
            BingLock.Release();
        }
    }

    private static async Task<(string Host, string Html)> FetchBingTranslatorPageAsync(CancellationToken token)
    {
        var uri = new Uri("https://cn.bing.com/translator");
        for (int hop = 0; hop < 5; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.TryAddWithoutValidation("User-Agent", BingUserAgent);
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                var next = location.IsAbsoluteUri ? location : new Uri(uri, location);
                if (!next.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) &&
                    !next.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("无法连接 Bing 翻译");
                if (!next.Host.Equals("bing.com", StringComparison.OrdinalIgnoreCase) &&
                    !next.Host.EndsWith(".bing.com", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("无法连接 Bing 翻译");
                uri = next.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
                    ? new UriBuilder(next) { Scheme = "https", Port = -1 }.Uri
                    : next;
                continue;
            }
            CheckResponse(response);
            var html = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
            return (uri.Host, html);
        }
        throw new InvalidOperationException("无法连接 Bing 翻译");
    }

    private static async Task<(string? Text, bool TokenExpired)> PostBingTranslateAsync(
        BingSession session, string text, string fromCode, string toCode, CancellationToken token)
    {
        var url = $"https://{session.Host}/ttranslatev3?isVertical=1&IG={Uri.EscapeDataString(session.Ig)}&IID={Uri.EscapeDataString(session.Iid)}";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["fromLang"] = fromCode,
                ["to"] = toCode,
                ["text"] = text,
                ["token"] = session.Token,
                ["key"] = session.Key,
                ["tryFetchingGenderDebiasedTranslations"] = "true"
            })
        };
        request.Headers.TryAddWithoutValidation("User-Agent", BingUserAgent);
        using var response = await Client.SendAsync(request, token).ConfigureAwait(false);
        CheckResponse(response);
        var json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
        return ParseBingTranslate(json);
    }

    private static async Task<string?> LookupBingAsync(
        BingSession session, string text, string fromCode, string toCode, bool fromChinese, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var url = $"https://{session.Host}/tlookupv3?isVertical=1&IG={Uri.EscapeDataString(session.Ig)}&IID={Uri.EscapeDataString(session.Iid)}";
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["from"] = fromCode,
                    ["to"] = toCode,
                    ["text"] = text,
                    ["token"] = session.Token,
                    ["key"] = session.Key
                })
            };
            request.Headers.TryAddWithoutValidation("User-Agent", BingUserAgent);
            using var response = await Client.SendAsync(request, deadline.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            var json = await response.Content.ReadAsStringAsync(deadline.Token).ConfigureAwait(false);
            return ParseBingLookup(json, fromChinese);
        }
        catch (Exception e) when (e is JsonException or HttpRequestException or IOException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            return null;
        }
    }

    [GeneratedRegex("""IG:\s*"([^"]+)""", RegexOptions.NonBacktracking)]
    private static partial Regex BingIgRegex();

    [GeneratedRegex("""data-iid\s*=\s*"([^"]+)""", RegexOptions.NonBacktracking)]
    private static partial Regex BingIidRegex();

    [GeneratedRegex("""params_AbusePreventionHelper\s*=\s*\[([^\]]+)\]""", RegexOptions.NonBacktracking)]
    private static partial Regex BingParamsRegex();

    internal static (string Ig, string Iid, string Key, string Token, long LifetimeMs) ParseBingConfig(string html)
    {
        var ig = BingIgRegex().Match(html).Groups[1].Value;
        var iid = BingIidRegex().Match(html).Groups[1].Value;
        var raw = BingParamsRegex().Match(html).Groups[1].Value;
        var parts = raw.Replace("\"", "").Split(',', StringSplitOptions.TrimEntries);
        if (ig.Length == 0 || iid.Length == 0 || parts.Length < 3 ||
            parts[0].Length == 0 || parts[1].Length == 0)
            throw new InvalidOperationException("无法获取 Bing 翻译凭据");
        long lifetime = long.TryParse(parts[2], out var ms) && ms > 0 ? ms : 3_600_000;
        return (ig, iid, parts[0], parts[1], lifetime);
    }

    internal static (string? Text, bool TokenExpired) ParseBingTranslate(string json)
    {
        var node = JsonNode.Parse(json);
        if (node is JsonObject obj)
        {
            if (obj["statusCode"]?.GetValue<int>() == 205) return (null, true);
            throw new InvalidOperationException("无法解析 Bing 翻译结果");
        }
        if (node is not JsonArray { Count: > 0 } array ||
            array[0] is not JsonObject first ||
            first["translations"] is not JsonArray { Count: > 0 } translations ||
            translations[0] is not JsonObject item ||
            item["text"]?.GetValue<string>() is not { Length: > 0 } text)
            throw new InvalidOperationException("未找到翻译结果");
        return (text, false);
    }

    internal static string? ParseBingLookup(string json, bool fromChinese)
    {
        if (JsonNode.Parse(json) is not JsonArray { Count: > 0 } array ||
            array[0] is not JsonObject first ||
            first["translations"] is not JsonArray { Count: > 0 } translations) return null;

        var grouped = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var node in translations)
        {
            if (node is not JsonObject item) continue;
            var pos = FormatPosTag(item["posTag"]?.GetValue<string>());
            var target = item["displayTarget"]?.GetValue<string>()?.Trim();
            if (string.IsNullOrEmpty(pos) || string.IsNullOrEmpty(target)) continue;
            if (!grouped.TryGetValue(pos, out var list))
            {
                grouped[pos] = list = [];
                order.Add(pos);
            }
            if (list.Count < 6 && !list.Contains(target)) list.Add(target);
        }
        if (order.Count == 0) return null;
        string separator = fromChinese ? "; " : "；";
        var lines = new List<string>(order.Count);
        foreach (var pos in order)
            lines.Add($"{pos} {string.Join(separator, grouped[pos])}");
        return string.Join("\n", lines);
    }

    private static string FormatPosTag(string? raw) => (raw ?? "").Trim().ToUpperInvariant() switch
    {
        "NOUN" => "n.",
        "VERB" => "v.",
        "ADJ" or "ADJECTIVE" => "adj.",
        "ADV" or "ADVERB" => "adv.",
        "PRON" or "PRONOUN" => "pron.",
        "PREP" or "PREPOSITION" => "prep.",
        "CONJ" or "CONJUNCTION" => "conj.",
        "DET" or "DETERMINER" => "det.",
        "MODAL" => "modal.",
        "INT" or "INTERJECTION" => "int.",
        "OTHER" => "其他",
        { Length: > 0 } other => other.ToLowerInvariant() + ".",
        _ => ""
    };

    private static List<string> SplitChars(string text, int maxChars)
    {
        var list = new List<string>();
        int start = 0;
        while (start < text.Length)
        {
            int end = start, paragraph = 0, sentence = 0, space = 0;
            while (end < text.Length)
            {
                if (!Rune.TryGetRuneAt(text, end, out var rune)) rune = Rune.ReplacementChar;
                if (end - start + rune.Utf16SequenceLength > maxChars) break;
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
