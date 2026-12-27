using System;
using System.Windows;
using Easydict.Preferences;
using Easydict.Selection;

namespace Easydict.Tests;

public static class SelectionChecks
{
    public static void Run()
    {
        CheckIconConditions();
        var screen = new Rect(0, 0, 1920, 1040);
        var mouse = new Point(360, 410);
        var icon = SelectionRules.Place(screen, mouse, 1);
        Check(icon == new Rect(378, 422, 23, 23));
        Check(SelectionRules.Near(icon, mouse, 1));
        Check(!SelectionRules.Near(icon, new Point(520, 435), 1));
        Check(!SelectionRules.Dragged(mouse, new Point(362, 412), 1));
        Check(SelectionRules.Dragged(mouse, new Point(352, 410), 2));

        // Right and bottom edges must never trigger a query on mouse release.
        Check(SelectionRules.Place(screen, new Point(1919, 1039), 1) == new Rect(1847, 1017, 23, 23));
        var secondary = new Rect(-2560, -800, 2560, 1400);
        Check(SelectionRules.Place(secondary, new Point(-500, -250), 2) == new Rect(-464, -226, 46, 46));
        foreach (var scale in new[] { 1, 1.25, 1.5, 1.75, 2 })
        {
            for (int i = 1; i <= 200; i++)
            {
                var cursor = new Point(-i, 599);
                var frame = SelectionRules.Place(secondary, cursor, scale);
                Check(!frame.IsEmpty && secondary.Contains(frame) && !frame.Contains(cursor));
                Check(SelectionRules.Near(frame, cursor, scale));
            }
        }
        Check(SelectionRules.Place(Rect.Empty, mouse, 1).IsEmpty);
    }

    private static void CheckIconConditions()
    {
        var defaults = new Settings();
        Check(!SelectionMonitor.ShouldShowIcon("  ", defaults));
        Check(SelectionMonitor.ShouldShowIcon("字", defaults));
        Check(!SelectionMonitor.ShouldShowIcon("hello", defaults with { SelectionEnabled = false }));

        var two = defaults with { MinSelectionLength = 2 };
        foreach (var single in new[] { "字", "𠀀", "e\u0301", "👩🏽‍💻", "🇨🇳" })
        {
            Check(!SelectionMonitor.ShouldShowIcon(" " + single + " ", two));
            Check(SelectionMonitor.ShouldShowIcon(single + "a", two));
        }
        var fifty = defaults with { MinSelectionLength = 50 };
        Check(!SelectionMonitor.ShouldShowIcon(new string('a', 48) + "👩🏽‍💻", fifty));
        Check(SelectionMonitor.ShouldShowIcon(new string('a', 49) + "👩🏽‍💻", fifty));
        Check(SelectionMonitor.ShouldShowIcon(new string('a', 16384), fifty));

        var skipChinese = defaults with { ExcludeChinese = true };
        var skipEnglish = defaults with { ExcludeEnglish = true };
        Check(!SelectionMonitor.ShouldShowIcon("中文", skipChinese));
        Check(SelectionMonitor.ShouldShowIcon("hello", skipChinese));
        Check(SelectionMonitor.ShouldShowIcon("中文", skipEnglish));
        Check(!SelectionMonitor.ShouldShowIcon("hello", skipEnglish));
        Check(!SelectionMonitor.ShouldShowIcon("apple苹果", skipChinese));
        Check(!SelectionMonitor.ShouldShowIcon("hello", skipChinese with { ExcludeEnglish = true }));
    }

    private static void Check(bool matches)
    {
        if (!matches) throw new InvalidOperationException("Unexpected selection behavior.");
    }
}
