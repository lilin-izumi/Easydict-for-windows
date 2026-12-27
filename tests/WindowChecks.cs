using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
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
        if (Hotkey.Parse("Ctrl+Alt+T") != (3u, 84u) || Hotkey.Parse("Ctrl+1") != (2u, 49u)
            || Hotkey.Parse("Shift+F2") != (4u, 113u)) throw new Exception("Hotkey mapping");

        Theme.Apply("Light");
        var options = new Settings { YoudaoEnabled = live };
        var panel = new QueryWindow(() => options, () => { }, _ => { }) { Opacity = 0 };
        try
        {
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
                WaitResult(view);
                SurfaceChecks.Capture((FrameworkElement)panel.Content, "Live-Word");
                panel.Open("This is a short sentence.");
                WaitResult(view);
                SurfaceChecks.Capture((FrameworkElement)panel.Content, "Live-Sentence");
            }
            Console.WriteLine($"Passive window: {view.ActualWidth:F1} by {view.ActualHeight:F1} DIP");
            panel.DismissPassive();
            if (panel.IsVisible || view.Query.Length != 0 || view.Cards.Children.Count != 0)
                throw new Exception("A passive panel did not dismiss cleanly.");
            var dialog = new SettingsWindow(options, _ => throw new Exception("Unexpected write"));
            var content = (Border)dialog.Content;
            content.Background = dialog.Background;
            content.Measure(new Size(432, 900));
            content.Arrange(new Rect(0,0,432,content.DesiredSize.Height));
            content.UpdateLayout();
            SurfaceChecks.Capture(content, "Preferences");
            dialog.Close();
        }
        finally
        {
            panel.Exiting = true;
            panel.Close();
        }
    }

    private static void WaitResult(QuerySurface surface)
    {
        var start = Stopwatch.StartNew();
        var card = (ResultCard)surface.Cards.Children[0];
        while (card.Body.Text.Length == 0 && start.ElapsedMilliseconds < 27000) Pump(100);
        Pump(200);
        if (card.RetryButton.IsVisible || card.Body.Text.Length == 0 || !card.Details.IsVisible)
            throw new Exception("Live query failed: " + card.Body.Text);
        Console.WriteLine("Live Youdao response " + card.Body.Text.Length + " chars");
        if (surface.Viewport.ScrollableHeight > 2) throw new Exception("Short translation should fit");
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
