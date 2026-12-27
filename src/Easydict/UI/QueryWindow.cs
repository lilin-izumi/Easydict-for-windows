using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Easydict.Layout;
using Easydict.Preferences;
using Easydict.Selection;

namespace Easydict.UI;

internal sealed class QueryWindow : Window
{
    // WPF sizes content in DIP. All monitor placement is computed in physical pixels.
    private const double Shadow = 14;
    private readonly Grid _root = new();
    internal readonly QuerySurface Surface = new();
    private readonly PanelLayout _layout = new();
    private readonly QuerySession _session;
    private readonly Func<Settings> _getSettings;
    private DispatcherOperation? _refresh;
    private readonly IntPtr _handle;
    private bool _pendingStream;
    private bool _placing;
    private bool _pinned;
    private bool _passive;
    private IntPtr _readingWindow;
    private readonly DispatcherTimer _foregroundCheck = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private double _width;
    internal bool DialogOpen { get; set; }
    internal bool Exiting { get; set; }
    internal event Action? CancelPendingOcr;
    internal event Action<double>? WidthSaved;
    internal event Action<int>? FontSizeChanged;

    internal QueryWindow(Func<Settings> getSettings, Action openSettings, Action<string> read)
    {
        _getSettings = getSettings;
        _width = Math.Clamp(getSettings().PanelWidth, 360, 1600);
        Title = "Easydict";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Width = _width + 2 * Shadow;
        Height = 220;
        var shade = new Border { CornerRadius = new CornerRadius(14), Margin = new Thickness(Shadow),
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = .24 }, IsHitTestVisible = false };
        shade.SetResourceReference(BackgroundProperty, "Panel");
        _root.Children.Add(shade);
        Surface.Margin = new Thickness(Shadow);
        _root.Children.Add(Surface);
        Content = _root;
        _session = new QuerySession(Surface, Schedule, read);
        Surface.Submit += Submit;
        Surface.Pasted += () =>
        {
            var settings = _getSettings();
            if (IsVisible && settings.AutoQueryPastedText) Submit();
        };
        Surface.Speak += read;
        Surface.TextEdited += () => { CancelPendingOcr?.Invoke(); _session.Cancel(); Schedule(false); };
        Surface.Gear.Click += (_, _) => openSettings();
        Surface.Pin.Click += (_, _) => TogglePin();
        Surface.Bar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource != Surface.Bar || e.ButtonState != MouseButtonState.Pressed) return;
            _layout.Detach();
            DragMove();
            Schedule(false);
        };
        AddGrip(HorizontalAlignment.Left);
        AddGrip(HorizontalAlignment.Right);
        DpiChanged += (_, _) => { if (IsVisible) Schedule(false); };
        Activated += (_, _) => EndPassive();
        _foregroundCheck.Tick += (_, _) =>
        {
            if (_readingWindow != MouseInput.Foreground) DismissPassive();
        };
        Deactivated += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            if (!IsActive && !DialogOpen && !_pinned && !_passive && IsVisible) Dismiss();
        }, DispatcherPriority.Background);
        PreviewKeyDown += WindowKey;
        _handle = new WindowInteropHelper(this).EnsureHandle();
    }

    private void AddGrip(HorizontalAlignment side)
    {
        var grip = new Thumb { Width = 6, HorizontalAlignment = side, Cursor = Cursors.SizeWE,
            Opacity = 0, Margin = new Thickness(Shadow - 2, Shadow + 12, Shadow - 2, Shadow + 12) };
        grip.DragStarted += (_, _) => _layout.Detach();
        grip.DragDelta += (_, e) =>
        {
            if (_placing) return;
            var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var area = CurrentArea(out var frame);
            if (area.IsEmpty) return;
            var left = side == HorizontalAlignment.Left;
            double room = left ? frame.Right - area.Left : area.Right - frame.Left;
            if (room <= 0) return;
            double width = Math.Clamp(frame.Width + e.HorizontalChange * scale * (left ? -1 : 1),
                                      Math.Min(360 * scale, room), room);
            _width = width / scale;
            if (left) frame.X = frame.Right - width;
            frame.Width = width;
            Move(frame, scale);
            Schedule(false);
        };
        grip.DragCompleted += (_, _) => WidthSaved?.Invoke(_width);
        _root.Children.Add(grip);
    }

    internal void Open(string? selected = null, bool activate = false, bool autoQuery = true)
    {
        bool focusEditor = activate || selected == null;
        Rect? intended = null;
        bool keep = _pinned && IsVisible;
        Surface.Editor.Text = selected ?? "";
        _session.Cancel();
        Surface.Cards.Children.Clear();
        Surface.Viewport.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        Surface.Viewport.ScrollToHome();
        if (selected != null && autoQuery) _session.Submit(_getSettings());
        if (!keep)
        {
            var cursor = MouseInput.Cursor;
            if (!double.IsFinite(cursor.X)) cursor = new Point();
            var area = MouseInput.WorkAreaAt(cursor);
            if (area.IsEmpty) return;
            var scale = MouseInput.ScaleAt(cursor);
            Surface.Editor.MaxHeight = Math.Max(65, area.Height / scale * .3);
            var width = Math.Min(Math.Round(_width * scale), area.Width);
            var frame = _layout.Place(area, cursor, width, DesiredHeight(width, scale), _getSettings().FollowMouse);
            intended = frame;
            Move(frame, scale);
        }
        // Unlike typing, hovering must preserve the selection in the source program.
        _passive = !focusEditor && !_pinned && !IsActive;
        ShowActivated = focusEditor;
        if (_passive)
        {
            _readingWindow = MouseInput.Foreground;
            _foregroundCheck.Start();
        }
        Topmost = true;
        if (!IsVisible) Show();
        // When the panel changes monitors WPF can apply WM_DPICHANGED during Show.
        if (intended is Rect target)
        {
            CurrentArea(out var actual);
            if (actual != target) Move(target, VisualTreeHelper.GetDpi(this).DpiScaleX);
        }
        if (focusEditor)
        {
            EndPassive();
            Activate();
            Surface.Editor.Focus();
            Keyboard.Focus(Surface.Editor);
        }
        Schedule(false);
    }

    private void EndPassive()
    {
        _passive = false;
        _foregroundCheck.Stop();
        Topmost = _pinned;
    }

    internal void DismissPassive()
    {
        if (_passive && IsVisible && !_pinned && !DialogOpen) Dismiss();
    }

    // Keep a pinned query intact while excluding it from the screen snapshot.
    internal bool BeforeCapture()
    {
        if (!IsVisible) return false;
        if (!_pinned) { Dismiss(); return false; }
        DisableAutoCopy();
        Hide();
        return true;
    }

    internal void AfterCapture()
    {
        if (!_pinned || IsVisible || Exiting) return;
        ShowActivated = false;
        Show();
        Schedule(false);
    }

    internal void DisableAutoCopy() => _session.DisableAutoCopy();

    internal void ResetResults()
    {
        _session.Cancel();
        Surface.Cards.Children.Clear();
        Schedule(false);
    }

    private void Submit()
    {
        CancelPendingOcr?.Invoke();
        _session.Submit(_getSettings());
    }

    internal void Dismiss()
    {
        CancelPendingOcr?.Invoke();
        EndPassive();
        _refresh?.Abort();
        _refresh = null;
        _session.Cancel();
        Hide();
        Surface.Editor.Clear();
        Surface.Cards.Children.Clear();
    }

    private void TogglePin()
    {
        _layout.Detach();
        Topmost = _pinned = !_pinned;
        Surface.Pin.Hint = _pinned ? "取消固定" : "固定窗口";
        Surface.Pin.SetResourceReference(ForegroundProperty, _pinned ? "Link" : "Faint");
    }

    private void WindowKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Dismiss();
        else if (e.Key is Key.OemPlus or Key.Add && Keyboard.Modifiers is ModifierKeys.Control or (ModifierKeys.Control | ModifierKeys.Shift))
            FontSizeChanged?.Invoke(1);
        else if (Keyboard.Modifiers != ModifierKeys.Control) return;
        else if (e.Key is Key.OemMinus or Key.Subtract) FontSizeChanged?.Invoke(-1);
        else if (e.Key == Key.P) TogglePin();
        else if (e.Key == Key.R) Submit();
        else if (e.Key == Key.T) Surface.Swap(null,null);
        else if (e.Key == Key.K) { Surface.Editor.Clear(); Surface.Editor.Focus(); }
        else if (e.Key == Key.I) Surface.Editor.Focus();
        else return;
        e.Handled = true;
    }

    private void Schedule(bool stream)
    {
        if (!IsVisible) return;
        // Coalesce changes within this dispatcher turn, before WPF renders new rows
        // in the old viewport. Batch growth takes precedence over streaming growth.
        if (_refresh != null)
        {
            _pendingStream &= stream;
            return;
        }
        _pendingStream = stream;
        _refresh = Dispatcher.InvokeAsync(() =>
        {
            _refresh = null;
            FitHeight(_pendingStream);
        }, DispatcherPriority.DataBind);
    }

    private double DesiredHeight(double pixelWidth, double scale)
    {
        // Let WPF round the border, toolbar and row sizes at the current DPI.
        Surface.Frame.Measure(new Size(pixelWidth / scale, double.PositiveInfinity));
        return Math.Ceiling(Surface.Frame.DesiredSize.Height * scale - 1e-6);
    }

    private Rect CurrentArea(out Rect frame)
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int pad = (int)Math.Round(Shadow * scale);
        GetWindowRect(_handle, out var r);
        frame = new Rect(r.Left + pad, r.Top + pad, Math.Max(1,r.Right-r.Left-2*pad), Math.Max(1,r.Bottom-r.Top-2*pad));
        return MouseInput.WorkAreaAt(new Point(frame.Left + frame.Width/2, frame.Top + frame.Height/2));
    }

    internal void FitHeight(bool stream)
    {
        if (!IsVisible || _placing) return;
        var area = CurrentArea(out var current);
        if (area.IsEmpty) return;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Surface.Editor.MaxHeight = Math.Max(65, area.Height / scale * .3);
        // Flush invalidated descendants before measuring the full unconstrained frame.
        Surface.UpdateLayout();
        var desired = DesiredHeight(current.Width, scale);
        var next = _layout.Resize(area, current, desired, stream, _pinned);
        if (next != current) Move(next, scale);
        // Only a real work-area or growth limit warrants a scrollbar.
        Surface.Viewport.VerticalScrollBarVisibility = desired > next.Height + .5
            ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
    }

    private void Move(Rect rect, double scale)
    {
        _placing = true;
        try
        {
            var pad = (int)Math.Round(Shadow * scale);
            SetWindowPos(_handle, 0, (int)Math.Round(rect.X)-pad, (int)Math.Round(rect.Y)-pad,
                (int)Math.Round(rect.Width)+pad*2, (int)Math.Round(rect.Height)+pad*2, 0x14);
        }
        finally { _placing = false; }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!Exiting) { e.Cancel = true; Dismiss(); }
        else { _refresh?.Abort(); _foregroundCheck.Stop(); _session.Dispose(); }
        base.OnClosing(e);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr z, int x, int y, int w, int h, uint flags);
}
