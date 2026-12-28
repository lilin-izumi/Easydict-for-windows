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
    NoPattern, Found, Empty, Unavailable, Busy, Timeout, Protected, OutsideWindow, TooLong, InvalidRanges
}

internal readonly struct SelectionRead(SelectionStatus status, string? text = null)
{
    internal SelectionStatus Status { get; } = status;
    internal string? Text { get; } = text;
    internal bool CanContinue => Status is SelectionStatus.NoPattern or SelectionStatus.Empty or SelectionStatus.Unavailable;
}

// Windows equivalent of SelectionWorkflow's accessibility path. Query only the
// hit control or its text container. Never request document text.
internal static class SelectionReader
{
    private const int MaxLength = 16384;
    private const int MaxDepth = 24;
    private const int TimeoutMs = 1500;

    // A nonresponsive third-party provider can outlive the timeout. Limit the
    // number of outstanding calls and keep all UI Automation access off the STA.
    private static readonly SemaphoreSlim Slots = new(2);

    internal static Task<string?> ReadAsync(nint source, Point anchor, int initialDelay, Func<bool> isCurrent) =>
        ReadWhenReadyAsync(initialDelay, isCurrent, active => ReadAt(source, anchor, active));

    internal static Task<string?> ReadFocusedAsync(nint source, Func<bool> isCurrent) =>
        ReadWhenReadyAsync(0, isCurrent, active => ReadFocused(source, active));

    internal delegate SelectionRead ReadSelection(Func<bool> active);

    internal static async Task<string?> ReadWhenReadyAsync(int initialDelay, Func<bool> isCurrent, ReadSelection read)
    {
        long started = Environment.TickCount64;
        long Elapsed() => Environment.TickCount64 - started;
        bool Active() => Elapsed() < TimeoutMs && isCurrent();

        // Absolute offsets from mouse-up, including time spent in earlier UIA calls.
        // Hover is a single immediate verification of the already displayed selection.
        int[] offsets = initialDelay == 0 ? [0] : [initialDelay, initialDelay + 60, initialDelay + 160];
        foreach (int offset in offsets)
        {
            long delay = offset - Elapsed();
            if (delay > 0) await Task.Delay((int)delay);
            if (!Active()) break;
            var result = await ReadOnceAsync(read, Active, TimeSpan.FromMilliseconds(Math.Max(0, TimeoutMs - Elapsed())));

            // No text, coordinates, window names, exception messages or settings in diagnostics.
            Debug.WriteLine($"Selection read: {result.Status} after {Elapsed()} ms");
            if (!Active()) break;
            if (result.Status == SelectionStatus.Found) return result.Text;
            if (!result.CanContinue && result.Status != SelectionStatus.Busy) break;
        }
        return null;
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

    private static SelectionRead ReadAt(nint source, Point anchor, Func<bool> active)
    {
        if (MouseInput.ExternalWindowAt(anchor) != source) return new(SelectionStatus.OutsideWindow);
        var focus = AutomationElement.FocusedElement;
        if (focus?.Current.IsPassword == true) return new(SelectionStatus.Protected);
        var hit = ReadAncestors(AutomationElement.FromPoint(anchor), source, active);
        if (!hit.CanContinue) return hit;

        // Only accept a focused view covering the hit point in the same native window.
        if (focus != null && active() && focus.Current.ProcessId != Environment.ProcessId &&
            focus.Current.BoundingRectangle.Contains(anchor) && BelongsTo(focus, source, active))
        {
            var result = ReadElement(focus, active);
            if (result.Status != SelectionStatus.NoPattern) return result;
        }
        return hit;
    }

    private static SelectionRead ReadFocused(nint source, Func<bool> active)
    {
        if (source == 0 || !active()) return new(SelectionStatus.OutsideWindow);
        var focus = AutomationElement.FocusedElement;
        if (focus?.Current.IsPassword == true) return new(SelectionStatus.Protected);
        if (focus != null && focus.Current.ProcessId != Environment.ProcessId && BelongsTo(focus, source, active))
        {
            var result = ReadAncestors(focus, source, active);
            if (!result.CanContinue) return result;
        }
        var cursor = MouseInput.Cursor;
        if (double.IsFinite(cursor.X) && MouseInput.ExternalWindowAt(cursor) == source)
            return ReadAt(source, cursor, active);
        return new(SelectionStatus.Empty);
    }

    private static SelectionRead ReadAncestors(AutomationElement? element, nint source, Func<bool> active)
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
            var result = ReadElement(element, active);
            if (!result.CanContinue) return result;
            if (result.Status != SelectionStatus.NoPattern) last = result;
            if (handle == source) break;
            element = TreeWalker.RawViewWalker.GetParent(element);
        }

        return last;
    }

    private static bool BelongsTo(AutomationElement? element, nint source, Func<bool> active)
    {
        for (int level = 0; element != null && level < MaxDepth && active(); level++)
        {
            nint handle = element.Current.NativeWindowHandle;
            if (handle != 0) return MouseInput.RootWindow(handle) == source;
            element = TreeWalker.RawViewWalker.GetParent(element);
        }
        return false;
    }

    private static SelectionRead ReadElement(AutomationElement element, Func<bool> active)
    {
        try
        {
            if (!element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern))
                return new(SelectionStatus.NoPattern);
            return ReadRanges(((TextPattern)pattern).GetSelection(), active);
        }
        catch (Exception error) when (!AccessDenied(error) &&
            error is ElementNotAvailableException or InvalidOperationException or NotSupportedException or COMException)
        {
            return new(SelectionStatus.Unavailable);
        }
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
    private static SelectionRead Clean(string? text)
    {
        if (string.IsNullOrEmpty(text)) return new(SelectionStatus.Empty);
        if (text.Length > MaxLength) return new(SelectionStatus.TooLong);
        string value = text.Replace("\uFFFC", "").Trim();
        return value.Length == 0 ? new(SelectionStatus.Empty) : new(SelectionStatus.Found, value);
    }
}
