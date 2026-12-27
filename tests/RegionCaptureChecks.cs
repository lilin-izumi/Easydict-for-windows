using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Easydict.Capture;
using Rectangle = System.Drawing.Rectangle;

namespace Easydict.Tests;

internal static class RegionCaptureChecks
{
    internal static void Run()
    {
        if (RegionCapture.SelectAsync(new CancellationToken(true)).GetAwaiter().GetResult() != null)
            throw new Exception("Pre-cancelled capture should stop before showing the overlay.");

        // A 1920x1080 secondary monitor above-left and a 4K primary monitor.
        var desktop = new Rectangle(-1920, -720, 5760, 2880);
        var first = new Point(-170, -80);
        var last = new Point(60, 120);
        var expected = new Int32Rect(1750, 640, 230, 200);
        if (RegionCapture.Selection(desktop, first, last) != expected ||
            RegionCapture.Selection(desktop, last, first) != expected ||
            RegionCapture.Selection(desktop, new Point(60, -80), new Point(-170, 120)) != expected ||
            RegionCapture.Selection(desktop, new Point(-2048, -800), new Point(3900, 2220)) !=
                new Int32Rect(0, 0, 5760, 2880))
            throw new Exception("Virtual desktop origin, drag direction or clipping changed the crop.");

        // Use only generated pixels. Verify the crop stays unscaled and is independent of the full image.
        const int width = 48, height = 32;
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            pixels[(y * width + x) * 4] = (byte)x;
            pixels[(y * width + x) * 4 + 1] = (byte)y;
        }
        var image = new WriteableBitmap(width, height, 144, 144, PixelFormats.Bgr32, null);
        var full = new Int32Rect(0, 0, width, height);
        image.WritePixels(full, pixels, width * 4, 0);
        if (RegionCapture.Crop(image, Int32Rect.Empty) != null ||
            RegionCapture.Crop(image, new Int32Rect(3, 3, 10, 18)) != null ||
            RegionCapture.Crop(image, new Int32Rect(3, 3, 16, 10)) != null)
            throw new Exception("Empty and accidental selections must cancel.");
        var crop = RegionCapture.Crop(image, new Int32Rect(21, 11, 27, 21));
        if (crop == null || !crop.IsFrozen || crop.PixelWidth != 27 || crop.PixelHeight != 21)
            throw new Exception("Expected a frozen, pixel-size result.");
        Array.Clear(pixels);
        image.WritePixels(full, pixels, width * 4, 0);
        var actual = new byte[27 * 21 * 4];
        crop.CopyPixels(actual, 27 * 4, 0);
        if (actual[0] != 21 || actual[1] != 11 || actual[^4] != 47 || actual[^3] != 31)
            throw new Exception("The standalone crop did not retain the original corner pixels.");
    }
}
