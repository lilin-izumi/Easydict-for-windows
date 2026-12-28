using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace Easydict.Selection;

internal enum SelectionStatus
{
    NoPattern, Found, Empty, Unavailable, Busy, Timeout, Protected, OutsideWindow, TooLong, InvalidRanges,
    ShortDrag, Filtered, Moved, Changed, CopyBlocked, ClipboardBusy, ClipboardUnsupported, CopyFailed, ClipboardChanged,
    RestoreFailed
}

internal readonly struct SelectionRead(SelectionStatus status, string? text = null, bool copied = false)
{
    internal SelectionStatus Status { get; } = status;
    internal string? Text { get; } = text;
    internal bool Copied { get; } = copied;
    internal bool CanContinue => Status is SelectionStatus.NoPattern or SelectionStatus.Empty or SelectionStatus.Unavailable;
}

// Windows equivalent of SelectionWorkflow's accessibility path. Query only the
// hit control or its text container. Never request document text.
internal static class SelectionReader
{
    internal const int MaxLength = 16384;
    private const int MaxDepth = 24;
    private const int TimeoutMs = 1500;

    // A nonresponsive third-party provider can outlive the timeout. Limit the
    // number of outstanding calls and keep all UI Automation access off the STA.
    private static readonly SemaphoreSlim Slots = new(2);

    internal static Task<SelectionRead> ReadAsync(SelectionRequest request, Func<bool> isCurrent) =>
        ReadWhenReadyAsync(request.Gesture, isCurrent, active => ReadAt(request, active),
            () => new SelectionSignal(request.Window));

    internal delegate SelectionRead ReadSelection(Func<bool> active);

    internal static async Task<SelectionRead> ReadWhenReadyAsync(SelectionGesture gesture, Func<bool> isCurrent,
        ReadSelection read, Func<SelectionSignal>? subscribe = null)
    {
        long started = Environment.TickCount64;
        long Elapsed() => Environment.TickCount64 - started;
        bool Active() => Elapsed() < TimeoutMs && isCurrent();

        int initial = gesture switch
        {
            SelectionGesture.Repeated => 150,
            SelectionGesture.Drag or SelectionGesture.Shift => 40,
            _ => 0
        };
        int[] offsets = gesture switch
        {
            SelectionGesture.Verify => [0, 45, 120],
            SelectionGesture.Shortcut => [0, 60, 180, 360],
            _ => [initial, initial + 60, initial + 160, initial + 400]
        };
        var result = new SelectionRead(SelectionStatus.Unavailable);
        SelectionSignal? signal = null;
        bool missingOnly = true;
        try
        {
            for (int i = 0; i < offsets.Length; i++)
            {
                // At most one early event read. A caret event must not consume the
                // scheduled retry that will see the actual selection.
                int delay = (int)Math.Max(0, offsets[i] - Elapsed());
                bool early = false;
                if (delay > 0)
                {
                    if (signal != null) early = await signal.WaitAsync(delay);
                    else await Task.Delay(delay);
                }
                if (!Active()) break;
                result = await ReadOnceAsync(read, Active, TimeSpan.FromMilliseconds(Math.Max(0, TimeoutMs - Elapsed())));
                Debug.WriteLine($"Selection read: {result.Status} after {Elapsed()} ms");
                if (!Active()) break;
                if (!result.CanContinue && result.Status != SelectionStatus.Busy) return result;
                missingOnly &= result.Status == SelectionStatus.NoPattern;
                if (i == 0 && gesture != SelectionGesture.Verify && result.Status != SelectionStatus.Busy)
                    signal = subscribe?.Invoke();
                if (early) i--;
            }
            if (!isCurrent()) return new(SelectionStatus.OutsideWindow);
            if (Elapsed() >= TimeoutMs) return new(SelectionStatus.Timeout);
            // A transient disappearance after an empty or invalid provider is
            // insufficient evidence to send a copy command.
            return !missingOnly && result.Status == SelectionStatus.NoPattern
                ? new(SelectionStatus.Unavailable) : result;
        }
        finally { signal?.Dispose(); }
    }

    private static async Task<SelectionRead> ReadOnceAsync(ReadSelection read, Func<bool> active, TimeSpan remaining)
    {
        if (!Slots.Wait(0)) return new(SelectionStatus.Busy);
        var pending = Task.Run(() =>
        {
            try { return active() ? read(active) : new SelectionRead(SelectionStatus.OutsideWindow); }
            catch (Exception error) when (AccessDenied(error))
            {
                return new SelectionRead(SelectionStatus.Protected);
            }
            catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException
                or COMException or ArgumentException or NotSupportedException or Win32Exception)
            {
                return new SelectionRead(SelectionStatus.Unavailable);
            }
            finally { Slots.Release(); }
        });
        try { return await pending.WaitAsync(remaining); }
        catch (TimeoutException) { return new(SelectionStatus.Timeout); }
    }

    private static bool AccessDenied(Exception error) =>
        error is UnauthorizedAccessException or Win32Exception { NativeErrorCode: 5 }
            or COMException { HResult: unchecked((int)0x80070005) };

    private static SelectionRead ReadAt(SelectionRequest request, Func<bool> active)
    {
        nint source = request.Window;
        if (source == 0 || !active()) return new(SelectionStatus.OutsideWindow);
        var focus = AutomationElement.FocusedElement;
        if (focus?.Current.IsPassword == true) return new(SelectionStatus.Protected);
        var result = new SelectionRead(SelectionStatus.NoPattern);
        if (request.Gesture == SelectionGesture.Shortcut)
        {
            if (focus != null && BelongsTo(focus, source, active))
                result = ReadAncestors(focus, source, active);
            if (!result.CanContinue) return result;
            var cursor = MouseInput.Cursor;
            if (double.IsFinite(cursor.X) && MouseInput.ExternalWindowAt(cursor) == source)
                result = Merge(result, ReadAncestors(AutomationElement.FromPoint(cursor), source, active));
            return result;
        }

        if (MouseInput.ExternalWindowAt(request.Anchor) != source) return new(SelectionStatus.OutsideWindow);
        result = Probe(request.Anchor);
        if (result.CanContinue && active() && request.Release != request.Anchor &&
            MouseInput.ExternalWindowAt(request.Release) == source)
            result = Merge(result, Probe(request.Release));
        if (result.CanContinue && active() && focus != null && BelongsTo(focus, source, active))
            result = Merge(result, ReadAncestors(focus, source, active, request, requireCoverage: true));
        return result;

        SelectionRead Probe(Point point)
        {
            try { return ReadAncestors(AutomationElement.FromPoint(point), source, active, request); }
            catch (Exception error) when (!AccessDenied(error) &&
                error is ElementNotAvailableException or InvalidOperationException or NotSupportedException or COMException)
            {
                return new(SelectionStatus.Unavailable);
            }
        }
    }

    private static SelectionRead Merge(SelectionRead previous, SelectionRead next) =>
        next.Status == SelectionStatus.NoPattern ? previous : next;

    private static SelectionRead ReadAncestors(AutomationElement? element, nint source, Func<bool> active,
        SelectionRequest? pointer = null, bool requireCoverage = false)
    {
        var last = new SelectionRead(SelectionStatus.NoPattern);
        for (int level = 0; element != null && level < MaxDepth; level++)
        {
            if (!active()) return new(SelectionStatus.OutsideWindow);
            var info = element.Current;
            if (info.ProcessId == Environment.ProcessId || info.IsPassword) return new(SelectionStatus.Protected);
            nint handle = info.NativeWindowHandle;
            if (handle != 0 && MouseInput.RootWindow(handle) != source) return new(SelectionStatus.OutsideWindow);

            // A leaf can expose TextPattern but have only a caret while its
            // document owns a selection spanning several paragraphs.
            if (!requireCoverage || pointer is not { } hit || hit.Touches(info.BoundingRectangle))
            {
                var result = ReadElement(element, active, pointer);
                if (!result.CanContinue) return result;
                last = Merge(last, result);
            }
            if (handle == source) break;
            element = TreeWalker.RawViewWalker.GetParent(element);
        }

        return last;
    }

    internal static bool BelongsTo(AutomationElement? element, nint source, Func<bool> active)
    {
        for (int level = 0; element != null && level < MaxDepth && active(); level++)
        {
            nint handle = element.Current.NativeWindowHandle;
            if (handle != 0) return MouseInput.RootWindow(handle) == source;
            element = TreeWalker.RawViewWalker.GetParent(element);
        }
        return false;
    }

    private static SelectionRead ReadElement(AutomationElement element, Func<bool> active, SelectionRequest? pointer)
    {
        try
        {
            if (!element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern))
                return new(SelectionStatus.NoPattern);
            var ranges = ((TextPattern)pattern).GetSelection();
            var result = ReadRanges(ranges, active);
            if (result.Status == SelectionStatus.Found && pointer is { } hit && active() &&
                !MatchesGesture(ranges, hit)) return new(SelectionStatus.Empty);
            return result;
        }
        catch (Exception error) when (!AccessDenied(error) &&
            error is ElementNotAvailableException or InvalidOperationException or NotSupportedException or COMException)
        {
            return new(SelectionStatus.Unavailable);
        }
    }

    private static bool MatchesGesture(TextPatternRange[] ranges, SelectionRequest hit)
    {
        // Some providers expose only text, or return no rectangles for off-screen ranges.
        // Reject an unrelated selection only when the provider has usable geometry.
        if (ranges.Length > 16) return true;
        bool measured = false;
        try
        {
            foreach (var range in ranges)
                foreach (var rect in range.GetBoundingRectangles())
                {
                    if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0) continue;
                    if (hit.Touches(rect)) return true;
                    measured = true;
                }
        }
        catch (Exception e) when (e is NotSupportedException or COMException { HResult: unchecked((int)0x80004001) })
        {
            return true;
        }
        return !measured;
    }

    // Only combine ranges from one GetSelection call. Never extend a range
    // across a gap: the intervening text may not belong to the selection.
    internal static SelectionRead ReadRanges(TextPatternRange[]? ranges, Func<bool> active)
    {
        if (ranges == null || ranges.Length == 0) return new(SelectionStatus.Empty);
        if (!active()) return new(SelectionStatus.OutsideWindow);
        if (ranges.Length > MaxLength || Array.Exists(ranges, static range => range == null))
            return new(SelectionStatus.InvalidRanges);
        if (ranges.Length == 1) return Clean(ranges[0].GetText(MaxLength + 1));
        try { return Combine(ranges, active); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or COMException)
        {
            // Endpoints from different or invalidated providers cannot be ordered safely.
            return new(SelectionStatus.InvalidRanges);
        }
    }

    private static SelectionRead Combine(TextPatternRange[] ranges, Func<bool> active)
    {
        const TextPatternRangeEndpoint start = TextPatternRangeEndpoint.Start, end = TextPatternRangeEndpoint.End;
        Array.Sort(ranges, (a, b) => active() ? a.CompareEndpoints(start, b, start) : 0);

        var text = new StringBuilder();
        TextPatternRange? previous = null;
        foreach (var range in ranges)
        {
            if (!active()) return new(SelectionStatus.OutsideWindow);
            string part = range.GetText(MaxLength + 1 - text.Length);
            if (string.IsNullOrEmpty(part)) continue;
            if (previous != null)
            {
                int gap = previous.CompareEndpoints(end, range, start);
                if (gap > 0) return new(SelectionStatus.InvalidRanges);
                if (gap < 0 && text[^1] is not ('\r' or '\n') && part[0] is not ('\r' or '\n'))
                    text.Append('\n');
            }
            if (text.Length + part.Length > MaxLength) return new(SelectionStatus.TooLong);
            text.Append(part);
            previous = range;
        }
        return Clean(text.ToString());
    }

    // Match EventMonitor.handleSelectedText and String.removeInvisibleChar.
    internal static SelectionRead Clean(string? text)
    {
        if (string.IsNullOrEmpty(text)) return new(SelectionStatus.Empty);
        if (text.Length > MaxLength) return new(SelectionStatus.TooLong);
        string value = text.Replace("\uFFFC", "").Trim();
        return value.Length == 0 ? new(SelectionStatus.Empty) : new(SelectionStatus.Found, value);
    }
}
