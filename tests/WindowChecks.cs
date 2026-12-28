using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Easydict.Capture;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Easydict.Platform;
using Easydict.Preferences;
using Easydict.Selection;
using Easydict.UI;

namespace Easydict.Tests;

internal static class WindowChecks
{
    public static void Run(bool live)
    {
        if (GlobalHotkeys.Parse("Alt+A") != (1u, 65u) || GlobalHotkeys.Parse("Alt+S") != (1u, 83u) ||
            GlobalHotkeys.Parse("Alt+Shift+S") != (5u, 83u) || GlobalHotkeys.Parse("Ctrl+Alt+T") != (3u, 84u) || GlobalHotkeys.Parse("Ctrl+1") != (2u, 49u)
            || GlobalHotkeys.Parse("Shift+F2") != (4u, 113u)) throw new Exception("Hotkey mapping");

        Theme.Apply("Light");
        var options = new Settings { YoudaoEnabled = live };
        var panel = new QueryWindow(() => options, () => { }, _ => { }) { Opacity = 0, IsHitTestVisible = false };
        try
        {
            using var scrollbars = new ScrollbarProbe(panel);
            var before = MouseInput.Foreground;
            panel.Open("good");
            Pump(260);
            if (!panel.IsVisible || panel.IsActive || MouseInput.Foreground != before)
                throw new Exception("A passive panel should remain visible without activation.");
            var view = panel.Surface;
            if (Math.Abs(view.ActualWidth - 420) > 2 || view.ActualHeight < 165)
                throw new Exception($"Panel geometry: {view.ActualWidth} x {view.ActualHeight}");
            if (live)
            {
                WaitResult(panel);
                SurfaceChecks.Capture((FrameworkElement)panel.Content, "Live-Word");
                panel.Open("This is a short sentence.");
                WaitResult(panel);
                SurfaceChecks.Capture((FrameworkElement)panel.Content, "Live-Sentence");
            }
            options = options with { YoudaoEnabled = false };
            CheckResultChanges(panel, scrollbars);
            Console.WriteLine($"Passive window: {view.ActualWidth:F1} by {view.ActualHeight:F1} DIP");
            panel.DismissPassive();
            if (panel.IsVisible || view.Query.Length != 0 || view.Cards.Children.Count != 0)
                throw new Exception("A passive panel did not dismiss cleanly.");
            PreferencesChecks.ShowDialog();
        }
        finally
        {
            panel.Exiting = true;
            panel.Close();
        }
    }

    private static void CheckResultChanges(QueryWindow panel, ScrollbarProbe scrollbars)
    {
        var view = panel.Surface;
        // As when editing font size in settings, keep the passive window alive
        // across foreground changes while measuring the result layout.
        panel.DialogOpen = true;
        panel.ResetResults();
        Pump(70);
        var card = new ResultCard("DeepSeek", "DeepSeek");
        view.Cards.Children.Add(card);
        card.Toggled += () => panel.FitHeight(false);
        panel.FitHeight(false);
        Settle(panel);

        for (int count = 1; count <= 4; count++)
        {
            card.Display(new string('译', count * 22), loading:true);
            panel.FitHeight(true);
            Pump(45);
        }
        Settle(panel);
        double previous = view.ActualHeight;
        Theme.SetFontSize(4);
        panel.FitHeight(false);
        Settle(panel);
        if (view.ActualHeight <= previous || card.Body.FontSize != 21 || view.Editor.FontSize != 21)
            throw new Exception($"Font resize failed: editor {view.Editor.FontSize}, result {card.Body.FontSize}, " +
                $"height {previous:F1} -> {view.ActualHeight:F1}, visible {panel.IsVisible}");
        Theme.SetFontSize(0);
        panel.FitHeight(false);
        Settle(panel);
        scrollbars.AssertNoFlash();
        scrollbars.Dispose();

        card.Display(new string('译', 6000));
        panel.FitHeight(false);
        Settle(panel);
        var viewport = view.Viewport;
        if (viewport.ComputedVerticalScrollBarVisibility != Visibility.Visible || viewport.ScrollableHeight <= 0)
            throw new Exception("Long text must remain scrollable");
        viewport.ScrollToBottom();
        Pump(60);
        if (viewport.VerticalOffset <= 0) throw new Exception("Scrolling did not move the viewport");
        card.Arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(panel);
        if (viewport.ComputedVerticalScrollBarVisibility == Visibility.Visible || viewport.ScrollableHeight > 1)
            throw new Exception("Collapsed text left an unnecessary scrollbar");

        using var reopened = new ScrollbarProbe(panel);
        panel.DialogOpen = false;
        panel.DismissPassive();
        if (panel.IsVisible) throw new Exception("Passive panel did not dismiss after settings closed");
        panel.Open("short");
        Pump(120);
        reopened.AssertNoFlash();
    }

    // Opt in: this briefly requests keyboard focus in the test process.
    public static void Input()
    {
        PreferencesChecks.Input();
        var panel = new QueryWindow(() => new Settings { YoudaoEnabled = false }, () => { }, _ => { }) { Opacity = 0 };
        using var hotkey = new GlobalHotkeys((_, _) => panel.Open());
        try
        {
            var shortcuts = new Settings
            {
                Hotkey = "Ctrl+Alt+Shift+F18", SelectHotkey = "Ctrl+Alt+Shift+F22", PasteboardHotkey = "Ctrl+Alt+Shift+F23",
                ScreenshotHotkey = "Ctrl+Alt+Shift+F19", OcrHotkey = "Ctrl+Alt+Shift+F20"
            };
            hotkey.Register(shortcuts);
            hotkey.Register(shortcuts with { ScreenshotHotkey = shortcuts.Hotkey, Hotkey = shortcuts.ScreenshotHotkey });
            try
            {
                hotkey.Register(shortcuts with { ScreenshotHotkey = "Ctrl+Alt+Shift+F21", OcrHotkey = shortcuts.Hotkey });
                throw new Exception("Duplicate shortcuts accepted");
            }
            catch (InvalidOperationException) { }
            if (hotkey.Registered(Shortcut.Input) != shortcuts.ScreenshotHotkey ||
                hotkey.Registered(Shortcut.Select) != shortcuts.SelectHotkey ||
                hotkey.Registered(Shortcut.Pasteboard) != shortcuts.PasteboardHotkey ||
                hotkey.Registered(Shortcut.Screenshot) != shortcuts.Hotkey ||
                hotkey.Registered(Shortcut.SilentOcr) != shortcuts.OcrHotkey)
                throw new Exception("Shortcut swap or rollback failed");
            hotkey.Register(shortcuts with { Hotkey = "Ctrl+Alt+Shift+F21", OcrHotkey = "", PasteboardHotkey = "" });
            if (hotkey.Registered(Shortcut.SilentOcr) != "" || hotkey.Registered(Shortcut.Pasteboard) != "")
                throw new Exception("Cleared shortcut still active");
            panel.Open("OCR sample", activate: true, autoQuery: false);
            Pump(100);
            if (panel.Surface.Query != "OCR sample" || !panel.Surface.Editor.IsKeyboardFocusWithin)
                throw new Exception("Preview should open in the editor");
            panel.Surface.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!panel.BeforeCapture() || panel.IsVisible) throw new Exception("Pinned panel in capture");
            panel.AfterCapture();
            Pump(70);
            if (!panel.IsVisible || panel.Surface.Query != "OCR sample")
                throw new Exception("Capture lost the pinned query");
            CheckOcrInterruption(panel);
            panel.Surface.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (panel.BeforeCapture() || panel.IsVisible) throw new Exception("Unpinned panel in capture");
            panel.Open("clipboard sample", activate: true);
            Pump(120);
            if (!panel.Surface.Editor.IsKeyboardFocusWithin || panel.Surface.Query != "clipboard sample")
                throw new Exception("Clipboard command did not activate the editor");
            panel.Dismiss();
            panel.Open("example");
            Pump(70);
            panel.Open();
            Pump(150);
            var view = panel.Surface;
            if (!view.Editor.IsKeyboardFocusWithin || view.Query != "")
                throw new Exception("Editor was not ready to type");
            var input = PresentationSource.FromVisual(view.Editor)!;
            void KeyDown(Key key) => view.Editor.RaiseEvent(
                new KeyEventArgs(Keyboard.PrimaryDevice, input, Environment.TickCount, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            using var scrollbars = new ScrollbarProbe(panel);
            // Substitute a deterministic result after the real submit handler has queued layout.
            var card = new ResultCard("有道词典", "Youdao");
            view.Submit += () => view.Cards.Children.Add(card);
            view.Editor.Text = "example";
            Pump(70);
            double initial = view.ActualHeight;
            KeyDown(Key.Enter);
            Settle(panel);
            if (SystemParameters.ClientAreaAnimation && !scrollbars.SawIntermediateHeight(initial, view.ActualHeight))
                throw new Exception("Enter skipped the loading row animation");
            if (!view.Cards.Children.Contains(card) || view.Viewport.ScrollableHeight > 1)
                throw new Exception("Enter did not present a fully visible loading row");
            scrollbars.AssertNoFlash();
            KeyDown(Key.Escape);
            if (panel.IsVisible) throw new Exception("Escape did not dismiss");
            Console.WriteLine("Hotkey registration, hover to input focus, Enter and Escape passed");
        }
        finally { panel.Exiting = true; panel.Close(); }
    }

    private static void CheckOcrInterruption(QueryWindow panel)
    {
        var sample = BitmapSource.Create(12, 12, 96, 96, PixelFormats.Bgr32, null, new byte[576], 48);
        sample.Freeze();
        var pending = new TaskCompletionSource<string>();
        int presentations = 0;
        var session = new CaptureSession(_ => Task.FromResult<BitmapSource?>(sample),
            (_, _) => presentations++, _ => throw new Exception("Unexpected OCR error"))
        { Recognize = (_, _) => pending.Task };
        panel.CancelPendingOcr += session.CancelRecognition;
        try
        {
            foreach (bool dismiss in new[] { false, true })
            {
                if (dismiss) panel.Surface.Editor.Clear();
                pending = new TaskCompletionSource<string>();
                var task = session.RunAsync(new Settings(), silent: false);
                if (dismiss) panel.Dismiss();
                else panel.Surface.Swap(null, null);
                pending.SetResult("obsolete");
                Pump(60);
                if (!task.IsCompletedSuccessfully || presentations != 0)
                    throw new Exception("Late OCR replaced a newer query or reopened the dismissed window");
            }
        }
        finally { panel.CancelPendingOcr -= session.CancelRecognition; }
        panel.Open("restored", activate: true, autoQuery: false);
    }

    // Check each frame, including loading and the interval between the result and a resize.
    // Checking ScrollableHeight only after a delay misses a transient WPF Auto scrollbar.
    private sealed class ScrollbarProbe : IDisposable
    {
        private readonly QueryWindow _panel;
        private readonly List<double> _heights = new();
        private int _flashes;
        private string? _first;

        public ScrollbarProbe(QueryWindow panel)
        {
            _panel = panel;
            CompositionTarget.Rendering += OnFrame;
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            if (!_panel.Surface.IsVisible) return;
            _heights.Add(_panel.Surface.ActualHeight);
            var viewport = _panel.Surface.Viewport;
            // A growing viewport clips the new rows until it reaches its target.
            // A visible scrollbar is still a failure on every single frame.
            if (viewport.ComputedVerticalScrollBarVisibility != Visibility.Visible &&
                (_panel.IsResizingContent || viewport.ScrollableHeight <= 1)) return;
            _flashes++;
            _first ??= $"viewport {viewport.ViewportHeight:F1}, extent {viewport.ExtentHeight:F1}";
        }

        public bool SawIntermediateHeight(double start, double end) =>
            _heights.Exists(h => h > start + 1 && h < end - 1);

        public void AssertNoFlash()
        {
            Console.WriteLine($"Query viewport: {_flashes} scrollbar frames in {_heights.Count} frames");
            if (_heights.Count == 0 || _flashes != 0 || _panel.Surface.Viewport.ScrollableHeight > 1)
                throw new Exception($"Unexpected scrollbar: {_first}");
        }

        public void Dispose() => CompositionTarget.Rendering -= OnFrame;
    }

    private static void WaitResult(QueryWindow panel)
    {
        var surface = panel.Surface;
        var start = Stopwatch.StartNew();
        var card = (ResultCard)surface.Cards.Children[0];
        while (card.Body.Text.Length == 0 && start.ElapsedMilliseconds < 27000) Pump(100);
        Settle(panel);
        if (card.RetryButton.IsVisible || card.Body.Text.Length == 0 || !card.Details.IsVisible)
            throw new Exception("Live query failed: " + card.Body.Text);
        Console.WriteLine("Live Youdao response " + card.Body.Text.Length + " chars");
        if (surface.Viewport.ScrollableHeight > 2) throw new Exception("Short translation should fit");
    }

    private static void Settle(QueryWindow panel)
    {
        var start = Stopwatch.StartNew();
        do { Pump(20); } while (panel.IsResizingContent && start.ElapsedMilliseconds < 2000);
        if (panel.IsResizingContent) throw new Exception("Panel resize did not settle");
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        wait.Tick += (_, _) => { wait.Stop(); frame.Continue = false; };
        wait.Start();
        Dispatcher.PushFrame(frame);
    }
}
