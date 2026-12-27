// Windows port of tisfeng/Easydict 2.31.0 (GPL-3.0), © 2026 izual.
// Easydict/View/Query/Window/{QueryWindowGeometry,QueryWindowPlacement,
// QueryWindowLayout,QueryWindowStreamingGrowth}.swift
using System;
using System.Windows;

namespace Easydict.Layout;

/// <summary>One panel, with a shared growth budget across all its result cards.
/// Supply the work area, cursor, and window bounds in the same top-left coordinate space.</summary>
public sealed class PanelLayout
{
    private enum Stage { Initial, First, Second }
    private const double Tolerance = 0.5;
    private Point? _anchor;
    private Stage _stage;
    private double _lastHeight;

    public Rect Place(Rect workArea, Point cursor, double width, double height, bool followMouse)
    {
        var topLeft = followMouse ? cursor : new Point(workArea.Right - width, workArea.Top);
        var frame = Fit(workArea, topLeft, width, height);
        _anchor = followMouse ? frame.TopLeft : null;
        _stage = Stage.Initial;
        _lastHeight = frame.Height;
        return frame;
    }

    /// <summary>Pinning or dragging fixes the top edge until the next independent placement.</summary>
    public void Detach() => _anchor = null;

    // An interrupted transition never reached the target used by Resize.
    internal void Interrupt(Rect visible)
    {
        if (_anchor.HasValue) _anchor = visible.TopLeft;
        _lastHeight = visible.Height;
    }

    public Rect Resize(Rect workArea, Rect current, double desiredHeight, bool streaming, bool pinned)
    {
        if (pinned || (_anchor is Point anchor &&
            (Math.Abs(anchor.X - current.X) > Tolerance || Math.Abs(anchor.Y - current.Y) > Tolerance)))
            Detach();

        // A monitor or taskbar change may have left the previous frame out of bounds.
        var frame = Fit(workArea, current.TopLeft, current.Width, current.Height);
        double available = workArea.Bottom - frame.Top;
        double height = Math.Clamp(desiredHeight, 0, workArea.Height);
        bool growing = height > _lastHeight;
        _lastHeight = height;

        if (_anchor.HasValue && growing)
        {
            // A complete result only displaces the panel by its overflow. A stream
            // reserves space below the panel, but the frame still hugs its content.
            if (streaming)
                available = StreamViewport(height, available, workArea.Height);
            else
                available = Math.Max(available, height);
        }

        var result = new Rect(frame.Left, workArea.Bottom - available, frame.Width, Math.Min(height, available));
        if (_anchor.HasValue) _anchor = result.TopLeft;
        return result;
    }

    private double StreamViewport(double height, double available, double screenHeight)
    {
        if (height - available < Tolerance || _stage == Stage.Second) return available;

        bool first = _stage == Stage.Initial && screenHeight * 0.4 - available >= Tolerance;
        double target = screenHeight * (first ? 0.4 : 0.7);
        if (target - available < Tolerance) return available;
        _stage = first ? Stage.First : Stage.Second;
        return target;
    }

    private static Rect Fit(Rect area, Point origin, double width, double height)
    {
        width = Math.Clamp(width, 0, area.Width);
        height = Math.Clamp(height, 0, area.Height);
        return new Rect(
            area.Left + Math.Clamp(origin.X - area.Left, 0, area.Width - width),
            area.Top + Math.Clamp(origin.Y - area.Top, 0, area.Height - height),
            width, height);
    }
}
