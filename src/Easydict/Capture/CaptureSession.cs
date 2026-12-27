using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Easydict.Preferences;
using Easydict.UI;

namespace Easydict.Capture;

// QueryWindowManager.capture(.translate) and BackgroundQuery.recognize (.copy).
// The copy-only path never opens the query window or calls a translation service.
internal sealed class CaptureSession(
    Func<CancellationToken, Task<BitmapSource?>> select,
    Action<string, bool> present, Action<string> notify)
{
    private CancellationTokenSource? _current;
    internal bool Selecting { get; private set; }

    internal Func<BitmapSource, CancellationToken, Task<string>> Recognize { get; init; } = LocalOcr.RecognizeAsync;
    internal Action<string> Copy { get; init; } = Clipboard.SetText;
    internal Func<uint> Sequence { get; init; } = TextActions.GetClipboardSequenceNumber;

    private static bool IsLink(string text)
    {
        string value = text.Trim();
        if (Uri.TryCreate(value, UriKind.Absolute, out var url) &&
            url.Scheme is "http" or "https" or "ftp" or "mailto") return true;
        return !value.Contains(' ') && value.Contains('.') &&
            Uri.TryCreate("https://" + value, UriKind.Absolute, out var bare) && bare.Host.Contains('.');
    }

    internal void Cancel() => _current?.Cancel();

    internal void CancelRecognition()
    {
        // BeforeCapture deliberately hides and clears an unpinned query.
        if (!Selecting) Cancel();
    }

    internal async Task RunAsync(Settings settings, bool silent, BitmapSource? image = null)
    {
        if (Selecting) return;
        Cancel();
        using var request = new CancellationTokenSource();
        _current = request;
        try
        {
            if (image == null)
            {
                Selecting = true;
                try { image = await select(request.Token); }
                finally { Selecting = false; }
            }
            if (image == null || request.IsCancellationRequested) return;
            bool copy = silent || settings.AutoCopyOcrText;
            uint sequence = copy ? Sequence() : 0;
            var text = await Recognize(image, request.Token);
            if (request.IsCancellationRequested || string.IsNullOrWhiteSpace(text)) return;
            if (copy)
            {
                // Don't replace content copied while the recognizer was busy.
                if (sequence == Sequence())
                {
                    try { Copy(text); }
                    catch (ExternalException) { notify("剪贴板正忙，请重试"); }
                }
                else if (silent) notify("剪贴板已更新，未复制识别结果");
            }
            // QuerySession.finishRecognition leaves a recognized link in the editor for review.
            if (!silent && !request.IsCancellationRequested)
            {
                _current = null;
                present(text, settings.AutoQueryOcrText && !IsLink(text));
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            if (!request.IsCancellationRequested)
                notify(e is InvalidOperationException ? e.Message : "文字识别失败，请重试");
        }
        finally
        {
            if (ReferenceEquals(_current, request)) _current = null;
        }
    }
}
