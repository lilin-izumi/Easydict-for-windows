// Windows port of tisfeng/Easydict 2.31.0 (GPL-3.0), © 2026 izual.
// View/Window/PopButtonWindow.swift and View/Query/Window/QueryWindowPlacement.swift
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Easydict.Selection;

internal static class SelectionRules
{
    internal const int Size = 23;

    internal static bool Dragged(Point start, Point end, double scale) =>
        Math.Max(Math.Abs(start.X - end.X), Math.Abs(start.Y - end.Y)) >= 4 * scale;

    // All coordinates here are physical pixels, including negative monitor origins.
    internal static Rect Place(Rect area, Point release, double scale)
    {
        var side = Math.Round(Size * scale);
        if (side <= 0 || area.Width < side || area.Height < side) return Rect.Empty;
        var right = area.Right - side;
        var x = release.X + Math.Round(18 * scale);
        var y = Math.Clamp(release.Y + Math.Round(12 * scale), area.Top, area.Bottom - side);
        // At screen corners, clamping alone could spawn the icon under the pointer.
        if (x >= right) x = Math.Max(area.Left, right - Math.Round(50 * scale));
        else if (x <= area.Left) x = Math.Min(right, area.Left + Math.Round(50 * scale));
        var frame = new Rect(x, y, side, side);
        return frame.Contains(release) ? Rect.Empty : frame;
    }

    internal static bool Near(Rect frame, Point cursor, double scale) =>
        (cursor - new Point(frame.Left + frame.Width / 2, frame.Top + frame.Height / 2)).Length <= 120 * scale;
}

internal sealed class SelectionIcon : Window
{
    private readonly nint _handle;

    internal SelectionIcon(Action activate, Func<bool>? allowHover = null)
    {
        const int size = SelectionRules.Size;
        Width = Height = size;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = ShowInTaskbar = Focusable = false;
        Topmost = true;
        var frames = BitmapDecoder.Create(new Uri("pack://application:,,,/Easydict;component/Resources/Selection.ico"),
            BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
        Content = new Image
        {
            Source = frames.MaxBy(frame => frame.PixelWidth),
            Stretch = Stretch.Fill,
            Clip = new RectangleGeometry(new Rect(0, 0, size, size), 5, 5)
        };
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        MouseEnter += (_, _) => { if (allowHover?.Invoke() ?? true) activate(); };
        PreviewMouseLeftButtonDown += (_, _) => activate();

        _handle = new WindowInteropHelper(this).EnsureHandle();
        const int exStyle = -20, noActivate = 0x08000000, toolWindow = 0x80;
        SetWindowLongW(_handle, exStyle, GetWindowLongW(_handle, exStyle) | noActivate | toolWindow);
    }

    internal void ShowAt(Rect frame)
    {
        const uint noActivate = 0x0010;
        SetWindowPos(_handle, new nint(-1), (int)frame.X, (int)frame.Y,
            (int)frame.Width, (int)frame.Height, noActivate);
        Show();
    }

    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(nint hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
}
