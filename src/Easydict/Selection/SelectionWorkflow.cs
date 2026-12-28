// Windows counterpart of Feature/Selection/SelectionWorkflow.swift.
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using Easydict.Preferences;

namespace Easydict.Selection;

internal enum SelectionGesture { Drag, Repeated, Shift, Shortcut, Verify }

internal readonly record struct SelectionRequest(nint Window, Point Anchor, Point Release, SelectionGesture Gesture,
    double Scale = 1, bool VerifyCopy = false)
{
    internal bool Touches(Rect bounds)
    {
        if (bounds.IsEmpty) return false;
        bounds.Inflate(12 * Scale, 12 * Scale);
        return bounds.Contains(Anchor) || bounds.Contains(Release);
    }
}

internal static class SelectionWorkflow
{
    internal static async Task<SelectionRead> ReadAsync(SelectionRequest request, Settings settings, Func<bool> current)
    {
        var result = await SelectionReader.ReadAsync(request, current);
        if (!MayCopy(request, settings, result.Status) || !current()) return result;
        return await SelectionCopy.ReadAsync(request, settings, current);
    }

    // Never copy after a real caret, a failed safety check, or a timed-out call.
    // Verification cannot upgrade a previously read-only gesture into a copy.
    internal static bool MayCopy(SelectionRequest request, Settings settings, SelectionStatus status) =>
        status == SelectionStatus.NoPattern && settings.CopyMode != SelectionCopyMode.Off &&
        (request.Gesture == SelectionGesture.Shortcut ||
            (settings.SelectionEnabled && settings.CopyMode == SelectionCopyMode.Automatic &&
             (request.Gesture != SelectionGesture.Verify || request.VerifyCopy)));
}

// Keep debugging limited to the gesture, result, method and elapsed time.
internal static class SelectionDiagnostics
{
    [Conditional("DEBUG")]
    internal static void Report(SelectionGesture gesture, SelectionStatus status, long started, bool copied = false) =>
        Debug.WriteLine($"Selection {gesture}: {status}, copied={copied}, {Environment.TickCount64 - started} ms");
}
