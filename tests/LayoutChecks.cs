using System;
using System.Windows;
using Easydict.Layout;

namespace Easydict.Tests;

public static class LayoutChecks
{
    public static void Run()
    {
        var panel = new PanelLayout();
        var area = new Rect(-1920, -50, 1920, 1000);
        var cursor = new Point(-1200, 750);

        var frame = panel.Place(area, cursor, 420, 140, false);
        Check(frame, -420, -50, 420, 140);
        Check(panel.Resize(area, frame, 1200, false, false), -420, -50, 420, 1000);

        // Preserve the original placement when there is room. Move only by the
        // actual overflow when a whole dictionary entry arrives at once.
        frame = panel.Place(area, cursor, 420, 140, true);
        Check(frame, -1200, 750, 420, 140);
        frame = panel.Resize(area, frame, 190, false, false);
        Check(frame, -1200, 750, 420, 190);
        frame = panel.Resize(area, frame, 250, false, false);
        Check(frame, -1200, 700, 420, 250);
        Check(panel.Resize(area, frame, 140, false, false), -1200, 700, 420, 140);

        // Starting another query midway through an upward move must not be
        // mistaken for a manual drag away from the mouse anchor.
        frame = panel.Place(area, cursor, 420, 140, true);
        panel.Resize(area, frame, 350, false, false);
        frame = new Rect(-1200, 720, 420, 230);
        panel.Interrupt(frame);
        Check(panel.Resize(area, frame, 300, false, false), -1200, 650, 420, 300);

        // A stream spends at most two moves. A batch may still grow after that.
        frame = panel.Place(area, cursor, 420, 140, true);
        frame = panel.Resize(area, frame, 201, true, false);
        Check(frame, -1200, 550, 420, 201);
        frame = panel.Resize(area, frame, 402, true, false);
        Check(frame, -1200, 250, 420, 402);
        frame = panel.Resize(area, frame, 800, true, false);
        Check(frame, -1200, 250, 420, 700);
        Check(panel.Resize(area, frame, 820, false, false), -1200, 130, 420, 820);

        // Re-measuring the same large response must not spend the second move.
        frame = panel.Place(area, cursor, 420, 140, true);
        frame = panel.Resize(area, frame, 460, true, false);
        Check(frame, -1200, 550, 420, 400);
        Check(panel.Resize(area, frame, 460, true, false), -1200, 550, 420, 400);
        frame = panel.Place(area, new Point(-1200, 550), 420, 140, true);
        Check(panel.Resize(area, frame, 450, true, false), -1200, 250, 420, 450);

        frame = panel.Place(area, cursor, 420, 140, true);
        frame = panel.Resize(area, frame, 250, false, true);
        Check(frame, -1200, 750, 420, 200);
        Check(panel.Resize(area, frame, 500, true, false), -1200, 750, 420, 200);
        frame = panel.Place(area, cursor, 420, 140, true);
        frame.Offset(15, 0);
        Check(panel.Resize(area, frame, 300, true, false), -1185, 750, 420, 200);
        frame = panel.Place(area, cursor, 420, 140, true);
        panel.Detach();
        Check(panel.Resize(area, frame, 300, false, false), -1200, 750, 420, 200);

        Check(panel.Place(area, new Point(-10, 940), 420, 140, true), -420, 810, 420, 140);
        var tiny = new Rect(80, 50, 250, 130);
        Check(panel.Place(tiny, cursor, 420, 400, true), 80, 50, 250, 130);

        // Example from upstream docs/design-docs/query-window-placement.md.
        var reference = new Rect(0, 0, 1700, 1084);
        frame = panel.Place(reference, new Point(100, 877), 420, 207, true);
        frame = panel.Resize(reference, frame, 220, true, false);
        Check(frame, 100, 650.4, 420, 220);
        frame = panel.Resize(reference, frame, 440, true, false);
        Check(frame, 100, 325.2, 420, 440);
    }

    private static void Check(Rect actual, double x, double y, double width, double height)
    {
        if (Math.Abs(actual.Left - x) > 0.001 || Math.Abs(actual.Top - y) > 0.001 ||
            Math.Abs(actual.Width - width) > 0.001 || Math.Abs(actual.Height - height) > 0.001)
            throw new InvalidOperationException($"Expected {new Rect(x, y, width, height)}, got {actual}.");
    }
}
