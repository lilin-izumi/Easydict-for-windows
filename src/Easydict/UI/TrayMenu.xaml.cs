using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Easydict.Selection;

namespace Easydict.UI;

internal sealed partial class TrayMenu : Window
{
    private readonly ButtonBase[] _items;
    private MouseInput? _mouse;

    internal TrayMenu(bool selectionEnabled, (string Key, Action Run) input, (string Key, Action Run) paste,
        Action toggleSelection, (string Key, Action Run) screenshot, (string Key, Action Run) silentOcr,
        Action settings, Action checkUpdates, Action exit, string? availableVersion = null)
    {
        InitializeComponent();
        AutomationProperties.SetAcceleratorKey(Input, input.Key);
        AutomationProperties.SetAcceleratorKey(Paste, paste.Key);
        AutomationProperties.SetAcceleratorKey(Screenshot, screenshot.Key);
        AutomationProperties.SetAcceleratorKey(SilentOcr, silentOcr.Key);
        Selection.IsChecked = selectionEnabled;
        if (availableVersion != null) Updates.Content = $"检查更新   v{availableVersion}";
        _items = [Input, Paste, Selection, Screenshot, SilentOcr, Preferences, Updates, Exit];
        Bind(Input, input.Run);
        Bind(Screenshot, screenshot.Run);
        Bind(SilentOcr, silentOcr.Run);
        Bind(Paste, paste.Run);
        Bind(Selection, toggleSelection);
        Bind(Preferences, settings);
        Bind(Updates, checkUpdates);
        Bind(Exit, exit);

        void Bind(ButtonBase item, Action run) => item.Click += (_, _) => { Close(); run(); };
    }

    internal void ShowAtCursor()
    {
        var cursor = MouseInput.Cursor;
        var area = MouseInput.WorkAreaAt(cursor);
        if (!double.IsFinite(cursor.X) || area.IsEmpty) { Close(); return; }
        var scale = MouseInput.ScaleAt(cursor);
        var handle = new WindowInteropHelper(this).EnsureHandle();

        void Place()
        {
            Card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var bounds = Position(cursor, area, Card.DesiredSize, scale);
            int pad = (int)Math.Round(Root.Padding.Left * scale);
            SetWindowPos(handle, 0, (int)bounds.X - pad, (int)bounds.Y - pad,
                (int)bounds.Width + 2 * pad, (int)bounds.Height + 2 * pad, 0x14);
        }

        // Move the hidden HWND onto the target monitor first. WPF may update its DPI on Show.
        Place();
        Show();
        if (!IsVisible) return;
        Place();
        if (!IsActive && !Activate()) { Close(); return; }
        Rows.Focus();
        if (!IsVisible) return;

        // A click on a non-activating surface (including parts of the taskbar)
        // sends neither a WPF mouse event nor a reliable Deactivated notification.
        try { _mouse = new MouseInput(OnButton); }
        catch (Win32Exception) { /* Deactivation, shadow clicks and Escape still work. */ }
    }

    private void OnButton(MouseInput.Button button, Point point, long _)
    {
        if (!IsVisible || button is not (MouseInput.Button.Down or MouseInput.Button.ShiftDown or MouseInput.Button.OtherDown) ||
            !double.IsFinite(point.X)) return;
        var local = Card.PointFromScreen(point);
        if (local.X < 0 || local.Y < 0 || local.X >= Card.ActualWidth || local.Y >= Card.ActualHeight)
            Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _mouse?.Dispose();
        _mouse = null;
        base.OnClosed(e);
    }

    // Keep the visible card inside the work area. Its transparent shadow can overlap the taskbar.
    internal static Rect Position(Point cursor, Rect area, Size card, double scale)
    {
        double gap = Math.Min(Math.Round(5 * scale), Math.Min(area.Width, area.Height) / 2);
        // The lower shadow should not intercept clicks on an icon in the overflow flyout.
        double cursorGap = Math.Round(12 * scale);
        double width = Math.Min(Math.Round(card.Width * scale), area.Width - 2 * gap);
        double height = Math.Min(Math.Round(card.Height * scale), area.Height - 2 * gap);
        double x = cursor.X > area.Left + area.Width / 2 ? cursor.X - width : cursor.X;
        double y = cursor.Y > area.Top + area.Height / 2 ? cursor.Y - height - cursorGap : cursor.Y + cursorGap;
        return new Rect(Math.Clamp(x, area.Left + gap, area.Right - width - gap),
            Math.Clamp(y, area.Top + gap, area.Bottom - height - gap), width, height);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (IsVisible) Close();
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (!Card.IsMouseOver) Close();
    }

    // Mouse and keyboard share a single highlight, even when an arrow moves it off the pointer.
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsActive) return;
        foreach (var item in _items)
            if (item.IsMouseOver) { item.Focus(); return; }
        Rows.Focus();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (IsActive) Rows.Focus();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        int i = Array.FindIndex(_items, item => item.IsKeyboardFocused);
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Home: _items[0].Focus(); break;
            case Key.End: _items[^1].Focus(); break;
            case Key.Tab when Keyboard.Modifiers == ModifierKeys.Shift:
            case Key.Up: _items[i <= 0 ? _items.Length - 1 : i - 1].Focus(); break;
            case Key.Tab:
            case Key.Down: _items[(i + 1) % _items.Length].Focus(); break;
            case Key.Enter when i >= 0:
                _items[i].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                break;
            default: return;
        }
        e.Handled = true;
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint z, int x, int y, int w, int h, uint flags);
}
