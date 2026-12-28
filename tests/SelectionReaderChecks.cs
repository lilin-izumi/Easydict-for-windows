using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Easydict.Preferences;
using Easydict.Selection;
using Easydict.UI;

namespace Easydict.Tests;

internal static class SelectionReaderChecks
{
    internal static void Run()
    {
        Task.Run(CheckSchedule).GetAwaiter().GetResult();

        // UIA reads only this hidden HWND. No focused-element lookup or clipboard.
        using var host = new HwndSource(new HwndSourceParameters("Selection checks", 120, 220)
        {
            WindowStyle = 0, ExtendedWindowStyle = 0x08000080
        });
        void Inspect(FrameworkElement editor, Action<TextPatternRange[]> inspect)
        {
            host.RootVisual = editor;
            editor.Measure(new Size(120, 220));
            editor.Arrange(new Rect(0, 0, 120, 220));
            editor.UpdateLayout();
            var hwnd = host.Handle;
            var task = Task.Run(() =>
            {
                var root = AutomationElement.FromHandle(hwnd);
                var control = root.FindFirst(TreeScope.Subtree,
                    new PropertyCondition(AutomationElement.IsTextPatternAvailableProperty, true));
                var pattern = (TextPattern)control.GetCurrentPattern(TextPattern.Pattern);
                inspect(pattern.GetSelection());
            }).WaitAsync(TimeSpan.FromSeconds(6));
            var frame = new DispatcherFrame();
            var dispatcher = Dispatcher.CurrentDispatcher;
            _ = task.ContinueWith(_ => dispatcher.InvokeAsync(() => frame.Continue = false), TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();
        }

        const string multiline = "one\r\n\r\n**two**\uFFFC\r\n- 三 👩🏽‍💻";
        foreach (string value in new[] { multiline, "A single paragraph wrapping across several lines",
                     "\uFFFC\r\n \uFFFC", "", new string('a', 16384), new string('a', 16385) })
        {
            var editor = new TextBox { Text = value, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true };
            editor.SelectAll();
            Inspect(editor, ranges =>
            {
                var result = SelectionReader.ReadRanges(ranges, () => true);
                string expected = value.Replace("\uFFFC", "").Trim();
                if (value.Length > 16384) Check(result.Status == SelectionStatus.TooLong);
                else if (expected.Length == 0) Check(result.Status == SelectionStatus.Empty);
                else Check(result.Text == expected);
                if (value.Length > 16384)
                {
                    var first = ranges[0].Clone();
                    var last = ranges[0].Clone();
                    first.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, -1);
                    last.MoveEndpointByRange(TextPatternRangeEndpoint.Start, first, TextPatternRangeEndpoint.End);
                    Check(SelectionReader.ReadRanges([first, last], () => true).Status == SelectionStatus.TooLong);
                }
            });
        }

        var rich = new RichTextBox();
        var first = new Paragraph(new Bold(new Run("first")));
        var second = new Paragraph(new Hyperlink(new Run("second")));
        rich.Document.Blocks.Clear();
        rich.Document.Blocks.Add(first);
        rich.Document.Blocks.Add(second);
        rich.Selection.Select(first.ContentStart, second.ContentEnd);
        Inspect(rich, ranges => Check(SelectionReader.ReadRanges(ranges, () => true).Text == "first\r\nsecond"));

        var split = new TextBox { Text = "abc123xyz" };
        split.SelectAll();
        Inspect(split, CheckRanges);
        Console.WriteLine("UI Automation multiline selections, range boundaries and retries passed");
    }

    private static void CheckRanges(TextPatternRange[] ranges)
    {
        var left = ranges[0].Clone();
        var right = ranges[0].Clone();
        left.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, -6);
        right.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, 6);
        // Reversed, disjoint ranges must never pick up the unselected gap.
        Check(SelectionReader.ReadRanges([right, left], () => true).Text == "abc\nxyz");
        right.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -3);
        Check(SelectionReader.ReadRanges([left, right], () => true).Text == "abc123xyz");
        right.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1);
        Check(SelectionReader.ReadRanges([left, right], () => true).Status == SelectionStatus.InvalidRanges);
    }

    private static async Task CheckSchedule()
    {
        int calls = 0;
        bool current = true;
        async Task<string?> Read(SelectionReader.ReadSelection read, SelectionGesture gesture = SelectionGesture.Drag) =>
            (await SelectionReader.ReadWhenReadyAsync(gesture, () => current, read)).Text;

        var text = await Read(_ => ++calls switch
        {
            1 => new(SelectionStatus.Empty),
            2 => throw new ElementNotAvailableException(),
            _ => new(SelectionStatus.Found, "ready")
        });
        Check(text == "ready" && calls == 3);
        calls = 0;
        Check(await Read(_ => { calls++; return new(SelectionStatus.Empty); }) == null && calls == 4);
        foreach (var status in new[] { SelectionStatus.Protected, SelectionStatus.OutsideWindow,
                     SelectionStatus.InvalidRanges, SelectionStatus.TooLong, SelectionStatus.Timeout })
        {
            calls = 0;
            Check(await Read(_ => { calls++; return new(status); }) == null && calls == 1);
        }
        calls = 0;
        Check(await Read(_ => { calls++; return new(SelectionStatus.Empty); }, SelectionGesture.Verify) == null && calls == 3);
        calls = 0;
        Check(await Read(_ => ++calls == 1 ? new(SelectionStatus.Unavailable) : new(SelectionStatus.Found, "ready"),
            SelectionGesture.Verify) == "ready" && calls == 2);
        calls = 0;
        Check(await Read(_ => ++calls < 4 ? new(SelectionStatus.NoPattern) : new(SelectionStatus.Found, "late")) == "late");
        calls = 0;
        var vanished = await SelectionReader.ReadWhenReadyAsync(SelectionGesture.Shortcut, () => true,
            _ => ++calls == 1 ? new(SelectionStatus.Empty) : new(SelectionStatus.NoPattern));
        Check(vanished.Status == SelectionStatus.Unavailable);
        calls = 0;
        calls = 0;
        Check(await Read(_ => { calls++; throw new UnauthorizedAccessException(); }) == null && calls == 1);

        // UIA can block after the caller times out. Do not start more attempts
        // for this gesture, or block the next gesture on that same provider.
        var release = new TaskCompletionSource();
        calls = 0;
        try
        {
            var slow = Read(_ =>
            {
                calls++;
                release.Task.Wait(TimeSpan.FromSeconds(5));
                return new(SelectionStatus.Found, "late");
            });
            Check(await slow.WaitAsync(TimeSpan.FromSeconds(3)) == null && calls == 1);
            Check(await Read(_ => new(SelectionStatus.Found, "next")) == "next");
        }
        finally { release.TrySetResult(); }

        calls = 0;
        Check(await Read(_ =>
        {
            current = false;
            calls++;
            return new(SelectionStatus.Found, "obsolete");
        }) == null && calls == 1);
        Check(await Read(_ => throw new Exception("An obsolete read started")) == null);
    }

    // Send synthetic packets only to our own dispatcher. Simulate the source
    // window and cursor so the test never reads another application's selection.
    internal static void Icons()
    {
        CheckSelectionSignal();
        var area = MouseInput.WorkAreaAt(new Point(0, 0));
        var release = new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
        if ((release - MouseInput.Cursor).Length < 140 * MouseInput.ScaleAt(release))
            release.X = area.Left + area.Width / 4;
        var origin = release - new Vector(100, 50);
        Hover(origin, release, area);
        Click(origin, release);
    }

    private static void CheckSelectionSignal()
    {
        using var host = new HwndSource(new HwndSourceParameters("Text event test", 260, 100)
            { WindowStyle = 0, ExtendedWindowStyle = 0x08000080 });
        var box = new TextBox { Text = "sample" };
        host.RootVisual = box;
        box.Measure(new Size(260, 100));
        box.Arrange(new Rect(0, 0, 260, 100));
        box.UpdateLayout();
        using var signal = new SelectionSignal(host.Handle);
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        timer.Tick += (_, _) => box.Select(0, box.SelectionLength == 1 ? 3 : 1);
        timer.Start();
        var observed = signal.WaitAsync(2500);
        var dispatcher = Dispatcher.CurrentDispatcher;
        _ = observed.ContinueWith(_ => dispatcher.InvokeAsync(() => frame.Continue = false), TaskScheduler.Default);
        try { Dispatcher.PushFrame(frame); }
        finally { timer.Stop(); }
        Check(observed.GetAwaiter().GetResult());
        Console.WriteLine("UI Automation selection change on a hidden text control passed");
    }

    private static void Flush() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
    private static void Send(int packet, Point at, bool shift = false) =>
        MouseInput.DispatchButtons((ushort)packet, at, Environment.TickCount64, shift);
    private static void Enter(SelectionIcon icon) => icon.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,
        Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent });

    private static void Click(Point origin, Point release)
    {
        var settings = new Settings { ClickQuery = true, YoudaoEnabled = false };
        var panel = new QueryWindow(() => settings, () => { }, _ => { }) { Opacity = 0 };
        try
        {
            int down = SystemParameters.SwapButtons ? 4 : 1, up = down * 2;
            int queries = 0, reads = 0;
            TaskCompletionSource<SelectionRead>? verification = null;
            using var monitor = new SelectionMonitor(text => { queries++; panel.Open(text); }, () => settings)
            {
                WindowAt = _ => 7, Foreground = () => 7, Cursor = () => release,
                Read = (request, _, _) =>
                {
                    reads++;
                    if (request.Gesture == SelectionGesture.Verify && verification != null) return verification.Task;
                    return Task.FromResult(new SelectionRead(SelectionStatus.Found, "sample"));
                }
            };
            monitor.ExternalPressed += panel.DismissPassive;
            var foreground = MouseInput.Foreground;
            Point ClickIcon(bool rawFirst)
            {
                reads = queries = 0;
                Send(down, origin);
                Send(up, release);
                Flush();
                var icon = Application.Current.Windows.OfType<SelectionIcon>().Single();
                Enter(icon);
                Check(icon.IsVisible && !icon.IsActive && !panel.IsVisible && reads == 1 && queries == 0);

                // WPF can deliver the press before the queued WM_INPUT callback runs.
                var point = icon.PointToScreen(new Point(11, 11));
                Send(down, point);
                if (rawFirst) Flush();
                icon.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
                Send(up, point);
                Flush();
                Check(reads == 2 && !icon.IsVisible && MouseInput.Foreground == foreground);
                return point;
            }

            foreach (bool rawFirst in new[] { false, true })
            {
                var point = ClickIcon(rawFirst);
                Check(queries == 1);
                Check(panel.IsVisible && !panel.IsActive && panel.Surface.Query == "sample");

                // The very next press is outside, even at the former icon position.
                Send(down, point);
                Send(up, point);
                Flush();
                Check(!panel.IsVisible && reads == 2);
            }

            // A new press during verification must still retire the pending query.
            verification = new TaskCompletionSource<SelectionRead>();
            var outside = ClickIcon(rawFirst: false);
            Send(down, outside);
            Send(up, outside);
            Flush();
            verification.SetResult(new(SelectionStatus.Found, "sample"));
            Flush();
            Check(queries == 0 && !panel.IsVisible);
        }
        finally { panel.Exiting = true; panel.Close(); }
        Console.WriteLine("Click-only selection and subsequent outside dismissal passed");
    }

    private static void Hover(Point origin, Point release, Rect area)
    {
        nint window = 7;
        var cursor = release;
        var before = MouseInput.Foreground;
        var reads = new List<SelectionRequest>();
        int queries = 0;
        string sample = "first\r\nsecond";
        bool copied = false;
        TaskCompletionSource<SelectionRead>? pending = null;
        using var monitor = new SelectionMonitor(text =>
        {
            Check(text == "first\r\nsecond");
            queries++;
        })
        {
            WindowAt = _ => window, Foreground = () => window, Cursor = () => cursor,
            Read = (request, _, _) =>
            {
                reads.Add(request);
                return pending?.Task ?? Task.FromResult(new SelectionRead(SelectionStatus.Found, sample, copied));
            }
        };
        int down = SystemParameters.SwapButtons ? 4 : 1, up = down * 2;

        Send(down, origin);
        Send(0x0400, release);
        Send(up, release);
        Flush();
        var icon = Application.Current.Windows.OfType<SelectionIcon>().Single();
        Check(icon.IsVisible && !icon.IsActive && MouseInput.Foreground == before && queries == 0);
        Check(reads.Count == 1 && reads[0].Anchor == release && reads[0].Gesture == SelectionGesture.Drag);
        Enter(icon);
        Enter(icon);
        Check(!icon.IsVisible && reads.Count == 2 && reads[1].Anchor == release &&
            reads[1].Gesture == SelectionGesture.Verify && !reads[1].VerifyCopy && queries == 1);

        Send(down, release, shift: true);
        Send(up, release);
        Flush();
        Check(icon.IsVisible && reads[^1].Gesture == SelectionGesture.Shift);

        Send(down, release);
        Send(up | 0x0800, release); // Scroll and release, with no pointer displacement.
        Flush();
        Check(icon.IsVisible);
        Send(0x0400, release);
        Flush();
        Check(!icon.IsVisible);

        Send(down, origin);
        Send(up, release);
        Flush();
        Check(icon.IsVisible && reads[^1].Anchor == origin && reads[^1].Release == release &&
            reads[^1].Gesture == SelectionGesture.Drag);
        sample = "changed";
        Enter(icon);
        Check(queries == 1 && !icon.IsVisible);

        // A delayed read must not put the badge directly under the cursor.
        var scale = MouseInput.ScaleAt(release);
        cursor = SelectionRules.Place(area, release, scale).TopLeft + new Vector(3, 3);
        Send(down, origin);
        Send(up, release);
        Flush();
        Check(icon.IsVisible && queries == 1);
        var topLeft = icon.PointToScreen(new Point());
        Check(!new Rect(topLeft, new Size(icon.ActualWidth * scale, icon.ActualHeight * scale)).Contains(cursor));
        Send(0x0400, release);
        cursor = release + new Vector(300 * scale, 0);
        Send(down, origin);
        Send(up, release);
        Flush();
        Check(!icon.IsVisible && queries == 1);
        cursor = release;

        // The provider finishes after another press or loss of foreground.
        foreach (bool loseFocus in new[] { false, true })
        {
            pending = new TaskCompletionSource<SelectionRead>();
            Send(down, origin);
            Send(up, release);
            Flush();
            if (loseFocus) window++;
            else Send(down == 1 ? 4 : 1, origin);
            Flush();
            pending.SetResult(new(SelectionStatus.Found, sample));
            Flush();
            Check(!icon.IsVisible && queries == 1);
        }
        pending = null;
        copied = true;
        sample = "first\r\nsecond";
        Send(down, origin);
        Send(up, release);
        Flush();
        Check(icon.IsVisible && !icon.IsActive && queries == 1);
        Enter(icon);
        Check(!icon.IsVisible && reads[^1].VerifyCopy && queries == 2);
        int readsBeforeShortDrag = reads.Count;
        Send(down, origin);
        Send(up, origin + new Vector(1, 0));
        Flush();
        Check(!icon.IsVisible && reads.Count == readsBeforeShortDrag && queries == 2);
        Console.WriteLine("Scroll selection, passive icon, hover verification and stale reads passed");
    }

    private static void Check(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new InvalidOperationException($"Selection reader check failed at line {line}");
    }
}
