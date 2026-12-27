using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Drawing = System.Drawing;
using SystemInformation = System.Windows.Forms.SystemInformation;

namespace Easydict.Capture;

// Feature/Screenshot/{Screenshot,ScreenshotOverlayView}.swift. The overlay only
// draws on the preview. OCR receives an independent copy of the selected pixels.
internal static class RegionCapture
{
    internal static async Task<BitmapSource?> SelectAsync(CancellationToken token)
    {
        if (token.IsCancellationRequested) return null;
        try
        {
            // Let the compositor remove the query window and tray menu first.
            DwmFlush();
            var desktop = SystemInformation.VirtualScreen;
            var image = Snapshot(desktop);
            if (token.IsCancellationRequested) return null;
            var overlay = new Overlay(desktop, image);
            using var registration = token.Register(() => overlay.Dispatcher.InvokeAsync(overlay.Cancel));
            var selection = await overlay.Select();
            return token.IsCancellationRequested ? null : Crop(image, selection);
        }
        catch (Exception error) when (error is ExternalException or InvalidOperationException or
            ArgumentException or OutOfMemoryException)
        {
            throw new InvalidOperationException("无法截取屏幕，请重试", error);
        }
    }

    private static BitmapSource Snapshot(Drawing.Rectangle desktop)
    {
        var image = new WriteableBitmap(desktop.Width, desktop.Height, 96, 96, PixelFormats.Bgr32, null);
        image.Lock();
        try
        {
            using var buffer = new Drawing.Bitmap(desktop.Width, desktop.Height, image.BackBufferStride,
                Drawing.Imaging.PixelFormat.Format32bppRgb, image.BackBuffer);
            using var graphics = Drawing.Graphics.FromImage(buffer);
            graphics.CopyFromScreen(desktop.Location, Drawing.Point.Empty, desktop.Size);
            image.AddDirtyRect(new Int32Rect(0, 0, desktop.Width, desktop.Height));
        }
        finally { image.Unlock(); }
        image.Freeze();
        return image;
    }

    // The virtual desktop may start above or to the left of the primary screen.
    // Both endpoints are physical pixels even on monitors with different scales.
    internal static Int32Rect Selection(Drawing.Rectangle desktop, Point first, Point last)
    {
        int X(Point p) => Math.Clamp((int)Math.Round(p.X), desktop.Left, desktop.Right) - desktop.Left;
        int Y(Point p) => Math.Clamp((int)Math.Round(p.Y), desktop.Top, desktop.Bottom) - desktop.Top;
        int x = X(first), y = Y(first), endX = X(last), endY = Y(last);
        return new Int32Rect(Math.Min(x, endX), Math.Min(y, endY), Math.Abs(x - endX), Math.Abs(y - endY));
    }

    internal static BitmapSource? Crop(BitmapSource image, Int32Rect area)
    {
        if (area.Width <= 10 || area.Height <= 10) return null;
        var copy = new WriteableBitmap(new CroppedBitmap(image, area));
        copy.Freeze();
        return copy;
    }

    private sealed class Overlay : Window
    {
        private readonly Drawing.Rectangle _desktop;
        private readonly RectangleGeometry _box = new();
        private readonly TaskCompletionSource<Int32Rect> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Point? _start;
        private Int32Rect _selection;
        private bool _closing;

        internal Overlay(Drawing.Rectangle desktop, BitmapSource image)
        {
            _desktop = desktop;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Cursor = Cursors.Cross;

            // One fixed pixel canvas spans the monitors. Only its WPF container
            // uses device-independent units, so the image and selection stay aligned.
            var mask = new GeometryGroup { FillRule = FillRule.EvenOdd };
            mask.Children.Add(new RectangleGeometry(new Rect(0, 0, desktop.Width, desktop.Height)));
            mask.Children.Add(_box);
            var preview = new Grid
            {
                Width = desktop.Width, Height = desktop.Height,
                Background = new ImageBrush(image),
                Children =
                {
                    new Path { Data = mask, Fill = Brushes.Black, Opacity = .3 },
                    new Path { Data = _box, Stroke = Brushes.White, StrokeThickness = 2 }
                }
            };
            RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.NearestNeighbor);
            Content = new Viewbox { Stretch = Stretch.Fill, Child = preview };
            Deactivated += (_, _) => Cancel();
            LostMouseCapture += (_, _) => { if (_start != null) Cancel(); };
            PreviewMouseRightButtonDown += (_, _) => Cancel();
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape || e.SystemKey == Key.Escape) Cancel(); };
            Closing += (_, _) => _closing = true;
            Closed += (_, _) => _completion.TrySetResult(_selection);
        }

        internal Task<Int32Rect> Select()
        {
            try
            {
                var handle = new WindowInteropHelper(this).EnsureHandle();
                HwndSource.FromHwnd(handle)!.AddHook(OnMessage);
                void Place()
                {
                    if (!SetWindowPos(handle, -1, _desktop.X, _desktop.Y, _desktop.Width, _desktop.Height, 0x10))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                }
                Place();
                Show();
                // WPF may apply WM_DPICHANGED when the window first becomes visible.
                if (IsVisible) Place();
                if (!IsActive && !Activate()) Cancel();
                return _completion.Task;
            }
            catch { Cancel(); throw; }
        }

        private nint OnMessage(nint hwnd, int message, nint wp, nint lp, ref bool handled)
        {
            if (message == 0x7E) Dispatcher.InvokeAsync(Cancel); // WM_DISPLAYCHANGE
            return 0;
        }

        internal void Cancel()
        {
            if (!_closing) Close();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            _start = PointToScreen(e.GetPosition(this));
            if (!CaptureMouse()) Cancel();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_start is not Point first) return;
            var rect = Selection(_desktop, first, PointToScreen(e.GetPosition(this)));
            _box.Rect = new Rect(rect.X, rect.Y, rect.Width, rect.Height);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (_start is not Point first || _closing) return;
            _selection = Selection(_desktop, first, PointToScreen(e.GetPosition(this)));
            _start = null;
            Close();
        }
    }

    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hwnd, nint z, int x, int y, int w, int h, uint flags);
}
