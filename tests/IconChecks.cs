using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Easydict.Tests;

internal static class IconChecks
{
    internal static void Run()
    {
        static BitmapSource Frame(string name, int size)
        {
            var uri = new Uri($"pack://application:,,,/Easydict;component/Resources/{name}.ico");
            var frames = BitmapDecoder.Create(uri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
            return new FormatConvertedBitmap(frames.Single(f => f.PixelWidth == size && f.PixelHeight == size),
                PixelFormats.Bgra32, null, 0);
        }

        static byte[] Pixels(BitmapSource image)
        {
            var buffer = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(buffer, image.PixelWidth * 4, 0);
            return buffer;
        }

        foreach (int size in new[] { 16, 24, 32, 48, 256 })
        {
            var app = Pixels(Frame("App", size));
            var badge = Pixels(Frame("Selection", size));
            // The white speech-bubble app artwork has transparent corners.
            if (app[3] > 50 || badge[0] - badge[2] < 80)
                throw new Exception("App and selection icon artwork mismatch");
        }

        var black = Pixels(Frame("TrayBlack", 32));
        var white = Pixels(Frame("TrayWhite", 32));
        int opaque = 0;
        for (int i = 0; i < black.Length; i += 4)
        {
            if (black[i + 3] != white[i + 3]) throw new Exception("Tray masks differ");
            if (black[i + 3] < 200) continue;
            opaque++;
            if (black[i] != 0 || white[i] != 255) throw new Exception("Tray foreground mismatch");
        }
        if (opaque == 0) throw new Exception("Empty tray mask");
        Console.WriteLine("App, tray and selection icon checks passed");
    }
}
