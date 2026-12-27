using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Easydict.Capture;
using Windows.Media.Ocr;

namespace Easydict.Tests;

internal static class LocalOcrChecks
{
    internal static void Run(bool live)
    {
        if (LocalOcr.CleanLine(" 中 文 ， 使 用 OCR 识 别 。  ") != "中文，使用 OCR 识别。" ||
            LocalOcr.CleanLine("  Hello ,  world ! ") != "Hello, world!" ||
            LocalOcr.CleanLine("A B ( 42 )") != "A B (42)" ||
            LocalOcr.CleanLine("  ") != "")
            throw new Exception("Windows OCR token spacing");
        if (LocalOcr.HasChineseText("H 刨 0 world!") || !LocalOcr.HasChineseText("文") ||
            !LocalOcr.HasChineseText("中文 Windows OCR") || LocalOcr.HasChineseText("Windows"))
            throw new Exception("OCR language selection");
        if (LocalOcr.ImageScale(200, 40, 4096) != 2 ||
            LocalOcr.ImageScale(8192, 120, 4096) != .5 ||
            LocalOcr.ImageScale(7680, 4320, 10000) != .5)
            throw new Exception("OCR scaling bounds");

        var blank = BitmapSource.Create(80, 60, 96, 96, PixelFormats.Bgr32, null, new byte[80 * 60 * 4], 80 * 4);
        blank.Freeze();
        try
        {
            LocalOcr.RecognizeAsync(blank, new CancellationToken(true)).GetAwaiter().GetResult();
            throw new Exception("Cancelled OCR completed");
        }
        catch (OperationCanceledException) { }
        if (!live) return;

        // Exercise the installed engines with generated glyphs. No screen or clipboard access.
        try
        {
            Read(blank);
            throw new Exception("Blank image produced OCR text");
        }
        catch (InvalidOperationException e) when (e.Message.Contains("未识别到文字") || e.Message.StartsWith("请在 Windows")) { }

        var languages = OcrEngine.AvailableRecognizerLanguages;
        if (languages.Any(l => l.LanguageTag.StartsWith("en-")))
        {
            // Some GDI surfaces contain a zeroed alpha channel despite opaque RGB.
            var sample = Draw("Hello world\nReading text", 16);
            int stride = sample.PixelWidth * 4;
            var pixels = new byte[stride * sample.PixelHeight];
            sample.CopyPixels(pixels, stride, 0);
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 0;
            var capture = BitmapSource.Create(sample.PixelWidth, sample.PixelHeight,
                96, 96, PixelFormats.Bgra32, null, pixels, stride);
            capture.Freeze();
            string text = Read(capture);
            if (!text.Contains("Hello world", StringComparison.OrdinalIgnoreCase) || !text.Contains('\n'))
                throw new Exception("English OCR lost spacing or lines");
            Console.WriteLine("Local English OCR passed");
        }
        if (languages.Any(l => l.LanguageTag.StartsWith("zh-Hans")))
        {
            string text = Read(Draw("学习中文\n本机 OCR 识别文字", 24));
            if (!text.Contains("学习中文") || !text.Contains("OCR") || !text.Contains('\n'))
                throw new Exception("Chinese and mixed OCR failed");
            Console.WriteLine("Local Chinese OCR passed");
        }
    }

    private static string Read(BitmapSource image) =>
        LocalOcr.RecognizeAsync(image, CancellationToken.None).GetAwaiter().GetResult();

    private static BitmapSource Draw(string text, double size)
    {
        var label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI, Microsoft YaHei UI"), size, Brushes.Black, 1);
        var image = new RenderTargetBitmap((int)label.Width + 32, (int)label.Height + 32, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, image.PixelWidth, image.PixelHeight));
            context.DrawText(label, new Point(16, 16));
        }
        image.Render(visual);
        image.Freeze();
        return image;
    }
}
