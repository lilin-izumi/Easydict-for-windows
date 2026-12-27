using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;

namespace Easydict.Selection;

// Windows equivalent of SelectionWorkflow's accessibility path. Query only the
// control where selection began or its text container. Never request document text.
internal static class SelectionReader
{
    // A nonresponsive third-party provider can outlive the timeout. Limit the
    // number of outstanding calls and keep all UI Automation access off the STA.
    private static readonly SemaphoreSlim Slots = new(2);

    internal static async Task<string?> ReadAsync(nint source, Point start)
    {
        if (!Slots.Wait(0)) return null;
        var read = Task.Run(() =>
        {
            try
            {
                if (MouseInput.Foreground != source || MouseInput.ExternalWindowAt(start) != source) return null;
                var focus = AutomationElement.FocusedElement;
                if (focus?.Current.IsPassword == true) return null;
                var element = AutomationElement.FromPoint(start);
                for (int level = 0; element != null && level < 12; level++)
                {
                    var info = element.Current;
                    if (info.ProcessId == Environment.ProcessId || info.IsPassword) return null;
                    if (element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern))
                        return ReadRange((TextPattern)pattern);
                    if (info.NativeWindowHandle == source) break;
                    element = TreeWalker.RawViewWalker.GetParent(element);
                }

                // Some editor hosts expose a text pattern only on the focused view.
                if (focus != null && focus.Current.ProcessId != Environment.ProcessId &&
                    focus.Current.BoundingRectangle.Contains(start) &&
                    focus.TryGetCurrentPattern(TextPattern.Pattern, out var focused))
                    return ReadRange((TextPattern)focused);
                return null;
            }
            catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException
                or UnauthorizedAccessException or COMException or ArgumentException or NotSupportedException
                or TimeoutException or Win32Exception)
            {
                return null;
            }
            finally { Slots.Release(); }
        });
        try { return await read.WaitAsync(TimeSpan.FromMilliseconds(1500)); }
        catch (TimeoutException) { return null; }
    }

    internal static string? ReadRange(TextPattern pattern)
    {
        const int maxLength = 16384;
        var ranges = pattern.GetSelection();
        if (ranges is not { Length: 1 }) return null;
        var text = ranges[0].GetText(maxLength + 1);
        if (string.IsNullOrWhiteSpace(text) || text.Length > maxLength) return null;
        return text.Trim();
    }
}
