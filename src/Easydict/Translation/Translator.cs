using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Easydict.Translation;

public sealed record TranslationResult(string Text, string? Phonetic = null, string? Headword = null)
{
    internal const string PhoneticSeparator = "    ";
}

public static partial class Translator
{
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.All,
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
        MaxResponseContentBufferSize = 2 * 1024 * 1024
    };

    public static Task<TranslationResult> YoudaoAsync(
        string text, string from, string to, CancellationToken token) =>
        QueryAsync(text, 25, token, ct => QueryYoudaoAsync(text.Trim(), from, to, ct));

    public static Task<TranslationResult> DeepSeekAsync(
        string text, string from, string to, string apiKey, string model,
        Action<string> onPartial, CancellationToken token) =>
        QueryAsync(text, 120, token, ct => QueryDeepSeekAsync(text, from, to, apiKey, model, onPartial, ct));

    // Keep the timeout active while reading SSE, even after receiving the HTTP headers.
    private static async Task<TranslationResult> QueryAsync(
        string text, int timeout, CancellationToken token,
        Func<CancellationToken, Task<TranslationResult>> send)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("请输入内容");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(timeout));
        try
        {
            var result = await send(deadline.Token).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new InvalidOperationException("请求超时，请重试");
        }
        catch (Exception error) when (error is IOException or HttpRequestException or JsonException)
        {
            token.ThrowIfCancellationRequested();
            throw new InvalidOperationException(error is JsonException ? "无法解析翻译结果" : "网络连接失败，请重试");
        }
    }

    private static void CheckResponse(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        var message = response.StatusCode switch
        {
            HttpStatusCode.PaymentRequired => "账户余额不足",
            HttpStatusCode.RequestEntityTooLarge => "文本过长",
            HttpStatusCode.TooManyRequests => "请求过于频繁，请稍后重试",
            _ => $"请求失败（HTTP {(int)response.StatusCode}）"
        };
        throw new InvalidOperationException(message);
    }
}
