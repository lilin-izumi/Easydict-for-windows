using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Easydict.Capture;

// Windows counterpart of AppleOCREngine. Only the selected pixels enter the local recognizer.
internal static class LocalOcr
{
    // Bound work even if a cancelled WinRT request takes time to unwind.
    private static readonly SemaphoreSlim Slot = new(1, 1);

    internal static async Task<string> RecognizeAsync(BitmapSource image, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        var ct = deadline.Token;
        try
        {
            // WPF sources from the picker are frozen. Keep conversion and WinRT activation off the UI thread.
            var work = Task.Run(async () =>
            {
                await Slot.WaitAsync(ct);
                try { return await ReadAsync(image, ct); }
                finally { Slot.Release(); }
            }, ct);
            return await work.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new InvalidOperationException("文字识别超时，请缩小所选区域后重试");
        }
        catch (Exception e) when (e is COMException or ArgumentException or NotSupportedException)
        {
            token.ThrowIfCancellationRequested();
            throw new InvalidOperationException("无法识别图片，请检查 Windows OCR 语言包或重新截图", e);
        }
    }

    private static async Task<string> ReadAsync(BitmapSource image, CancellationToken token)
    {
        var installed = OcrEngine.AvailableRecognizerLanguages;
        var zh = installed.FirstOrDefault(l => l.LanguageTag.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase))
              ?? installed.FirstOrDefault(l => l.LanguageTag.StartsWith("zh-", StringComparison.OrdinalIgnoreCase));
        var en = installed.FirstOrDefault(l => l.LanguageTag.StartsWith("en-", StringComparison.OrdinalIgnoreCase));
        var chinese = zh == null ? null : OcrEngine.TryCreateFromLanguage(zh);
        var english = en == null ? null : OcrEngine.TryCreateFromLanguage(en);
        if (chinese == null && english == null)
            throw new InvalidOperationException("请在 Windows 语言设置中安装简体中文或英语的 OCR 语言包");

        token.ThrowIfCancellationRequested();
        using var bitmap = ConvertPixels(image);
        // The Chinese recognizer handles mixed scripts, but can insert spurious Han
        // characters into Latin text. Retry predominantly Latin samples with English.
        var text = chinese == null ? "" : await ReadLines(chinese);
        if (english != null && !HasChineseText(text))
        {
            var latin = await ReadLines(english);
            if (latin.Length > 0) text = latin;
        }
        if (text.Length == 0)
            throw new InvalidOperationException("未识别到文字，请检查所选区域和 Windows OCR 语言包");
        return text;

        async Task<string> ReadLines(OcrEngine engine)
        {
            token.ThrowIfCancellationRequested();
            var result = await engine.RecognizeAsync(bitmap).AsTask(token);
            token.ThrowIfCancellationRequested();
            return string.Join(Environment.NewLine, result.Lines.Select(line => CleanLine(line.Text))
                .Where(line => line.Length > 0));
        }
    }

    private static SoftwareBitmap ConvertPixels(BitmapSource image)
    {
        double scale = ImageScale(image.PixelWidth, image.PixelHeight, OcrEngine.MaxImageDimension);
        // Desktop capture can return valid RGB with zero alpha. Strip alpha before
        // scaling, or WIC will premultiply the channels and erase those pixels.
        if (image.Format != PixelFormats.Bgr32)
            image = new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0);
        if (scale != 1) image = new TransformedBitmap(image, new ScaleTransform(scale, scale));
        int width = image.PixelWidth, height = image.PixelHeight;
        var pixels = new byte[checked(width * height * 4)];
        image.CopyPixels(pixels, width * 4, 0);
        return SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Bgra8,
            width, height, BitmapAlphaMode.Ignore);
    }

    internal static double ImageScale(int width, int height, uint limit)
    {
        // Enlarge small glyphs, keeping the scratch bitmap within a 4K frame.
        double byArea = Math.Sqrt(3840d * 2160 / width / height);
        return Math.Min(2, Math.Min(byArea, (double)limit / Math.Max(width, height)));
    }

    private static bool IsHan(char c) => c is >= '\u3400' and <= '\u9fff';

    internal static bool HasChineseText(string text)
    {
        int han = 0, latin = 0;
        foreach (var c in text)
        {
            if (IsHan(c) && ++han >= 2) return true;
            if (char.IsAsciiLetter(c)) latin++;
        }
        return han > 0 && latin <= 3;
    }

    // Windows inserts spaces between OCR tokens, even between individual ideographs.
    internal static string CleanLine(string line)
    {
        const string punctuation = "，。；：！？、“”‘’《》【】（）…";
        var text = new StringBuilder(line.Length);
        bool space = false;
        foreach (char c in line)
        {
            if (char.IsWhiteSpace(c)) { space = true; continue; }
            if (space && text.Length > 0)
            {
                char prev = text[^1];
                if (!(IsHan(prev) && IsHan(c)) && !punctuation.Contains(prev) && !punctuation.Contains(c)
                    && !",.;:!?)]".Contains(c) && !"([".Contains(prev))
                    text.Append(' ');
            }
            text.Append(c);
            space = false;
        }
        return text.ToString();
    }
}
