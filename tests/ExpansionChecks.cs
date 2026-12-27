using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Easydict.Preferences;
using Easydict.Translation;
using Easydict.UI;

namespace Easydict.Tests;

internal static class ExpansionChecks
{
    internal static void Run()
    {
        Theme.Apply("Light");
        var options = new Settings { YoudaoEnabled = false, SelectionEnabled = false };
        var panel = new QueryWindow(() => options, () => { }, _ => { })
            { Opacity = 0, IsHitTestVisible = false, DialogOpen = true };
        var view = panel.Surface;
        var heights = new List<double>();
        bool motion = SystemParameters.ClientAreaAnimation;
        bool scrollbar = false, arrowTurned = false;
        var first = new ResultCard("有道词典", "Youdao");
        var second = new ResultCard("DeepSeek", "DeepSeek");
        var arrow = (RotateTransform)((FrameworkElement)second.Arrow.Content).RenderTransform;

        void Sample(object? sender, EventArgs e)
        {
            if (!view.IsVisible) return;
            scrollbar |= view.Viewport.ComputedVerticalScrollBarVisibility == Visibility.Visible;
            arrowTurned |= arrow.Angle is < -1 and > -89;
            if (heights.Count == 0 || Math.Abs(heights[^1] - view.ActualHeight) > .01)
                heights.Add(view.ActualHeight);
        }

        double SettledHeight()
        {
            Pump(2000, () => !panel.IsResizingContent);
            if (!view.IsVisible || panel.IsActive || panel.IsResizingContent || scrollbar ||
                view.Viewport.ScrollableHeight > 1)
                throw new Exception("Passive query did not settle cleanly");
            return view.ActualHeight;
        }

        double CheckMotion(double start, int direction)
        {
            double end = SettledHeight();
            double previous = start;
            bool intermediate = false;
            foreach (double height in heights)
            {
                if ((height - previous) * direction < -1 || (end - height) * direction < -1)
                    throw new Exception("Query height reversed or overshot its target");
                intermediate |= (height - start) * direction > 1 && (end - height) * direction > 1;
                previous = height;
            }
            if (!motion && direction < 0 && intermediate)
                throw new Exception("Card collapse ignored reduced motion");
            if ((end - start) * direction < 20 || (motion && !intermediate))
                throw new Exception($"Query height jumped or stalled ({start:F1} to {end:F1} DIP)");
            heights.Clear();
            return end;
        }

        CompositionTarget.Rendering += Sample;
        try
        {
            panel.Open("sample", autoQuery: false);
            double empty = SettledHeight();
            // Exercise the same callback ordering as a dictionary response followed
            // by a stream, without using the clipboard, network or saved keys.
            using var session = new QuerySession(view, panel.ScheduleResult, _ => { });
            session.Submit(options);
            var dictionary = new TaskCompletionSource<TranslationResult>();
            var stream = new TaskCompletionSource<TranslationResult>();
            Action<string>? publish = null;
            session.Add(first, false, (_, _) => dictionary.Task);
            session.Add(second, true, (send, _) => { publish = send; return stream.Task; });
            double waiting = SettledHeight();
            if (arrow.Angle != 0) throw new Exception("Pending card showed an expanded arrow");
            heights.Clear();

            dictionary.SetResult(new TranslationResult("示例"));
            Pump(500, () => first.Details.IsVisible);
            double single = CheckMotion(waiting, 1);
            for (int count = 1; count <= 4; count++)
            {
                publish!(new string('译', count * 22));
                Pump(40);
            }
            stream.SetResult(new TranslationResult(new string('译', 88)));
            Pump(500, () => !second.Busy.IsVisible);
            double both = CheckMotion(single, 1);
            if (arrowTurned != motion || arrow.Angle != -90 || second.Busy.IsVisible)
                throw new Exception("Unexpected loading or arrow state after streaming");
            second.Arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (Math.Abs(CheckMotion(both, -1) - single) > 1)
                throw new Exception("Collapsed card left excess space");
            Pump(500, () => arrow.Angle == 0);
            if (arrow.Angle != 0) throw new Exception("Arrow stayed open after collapse");

            second.Arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(500, () => view.ActualHeight > single + 1);
            // Reverse a click mid-transition. No stale completion may enlarge it again.
            var current = view.ActualHeight;
            heights.Clear();
            second.Arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (Math.Abs(SettledHeight() - single) > 1 || heights.Exists(h => h > current + 1))
                throw new Exception("Rapid collapse continued toward the previous target");

            second.Arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(500, () => view.ActualHeight > single + 1);
            panel.Dismiss();
            heights.Clear();
            panel.Open("short", autoQuery: false);
            Pump(300);
            if (view.Query != "short" || view.Cards.Children.Count != 0 ||
                Math.Abs(SettledHeight() - empty) > 1 || heights.Exists(h => Math.Abs(h - empty) > 1))
                throw new Exception("An interrupted resize carried over to the next query");
            Console.WriteLine($"Query expansion, streaming, collapse and reopen passed (motion: {motion})");
        }
        finally
        {
            CompositionTarget.Rendering -= Sample;
            panel.Exiting = true;
            panel.Close();
        }
    }

    private static void Pump(int timeout, Func<bool>? until = null)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(until == null ? timeout : 15) };
        long deadline = Environment.TickCount64 + timeout;
        timer.Tick += (_, _) =>
        {
            if (until != null && !until() && Environment.TickCount64 < deadline) return;
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
