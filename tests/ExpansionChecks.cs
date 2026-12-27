using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Easydict.Preferences;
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
        bool scrollbar = false, animated = false;

        void Sample(object? sender, EventArgs e)
        {
            if (!view.IsVisible) return;
            scrollbar |= view.Viewport.ComputedVerticalScrollBarVisibility == Visibility.Visible;
            animated |= panel.IsResizingContent;
            if (heights.Count == 0 || Math.Abs(heights[^1] - view.ActualHeight) > .01)
                heights.Add(view.ActualHeight);
        }

        double SettledHeight()
        {
            Pump(2000, () => !panel.IsResizingContent);
            if (!view.IsVisible || panel.IsActive || panel.IsResizingContent || scrollbar ||
                view.Viewport.ScrollableHeight > 1 || (!motion && animated))
                throw new Exception("Passive query did not settle cleanly or ignored reduced motion");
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
            var first = new ResultCard("有道词典", "Youdao");
            var second = new ResultCard("DeepSeek", "DeepSeek");
            view.Cards.Children.Add(first);
            view.Cards.Children.Add(second);
            second.Toggled += () => panel.FitHeight(false);
            panel.FitHeight(false);
            double waiting = SettledHeight();
            heights.Clear();

            first.Display("示例");
            panel.FitHeight(false);
            double single = CheckMotion(waiting, 1);
            for (int count = 1; count <= 4; count++)
            {
                second.Display(new string('译', count * 22), loading: count < 4);
                panel.FitHeight(true);
                if (count < 4) Pump(32);
            }
            double both = CheckMotion(single, 1);
            second.Arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (Math.Abs(CheckMotion(both, -1) - single) > 1)
                throw new Exception("Collapsed card left excess space");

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
