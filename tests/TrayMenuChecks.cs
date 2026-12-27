using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Easydict.UI;

namespace Easydict.Tests;

internal static class TrayMenuChecks
{
    internal static void Run(bool render)
    {
        foreach (var theme in new[] { "Light", "Dark" })
        {
            Theme.Apply(theme);
            for (int index = 0; index < 7; index++)
            {
                bool enabled = index % 2 == 0;
                string shortcut = enabled ? "Alt+A" : "Ctrl+Alt+Shift+F24";
                bool closed = false;
                int called = -1;
                Action Record(int action) => () =>
                {
                    if (!closed || called != -1) throw new Exception("Menu action must run once after dismissal");
                    called = action;
                };
                string ocr = enabled ? "Alt+Shift+S" : "Ctrl+Alt+Shift+F20";
                var menu = new TrayMenu(enabled, (shortcut, Record(0)), Record(1), Record(2),
                    ("Alt+S", Record(3)), (ocr, Record(4)), Record(5), Record(6));
                menu.Closed += (_, _) => closed = true;
                var root = menu.Root;
                root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                root.Arrange(new Rect(new Point(), root.DesiredSize));
                root.UpdateLayout();
                var items = menu.Rows.Children.OfType<ButtonBase>().ToArray();
                if (items.Length != 7 || menu.WindowStyle != WindowStyle.None || menu.ShowInTaskbar ||
                    menu.Card.ActualWidth is < 220 or > 300 || menu.Card.ActualHeight is < 242 or > 278)
                    throw new Exception("Unexpected tray menu layout");
                var check = (Path)menu.Selection.Template.FindName("Check", menu.Selection);
                if ((check.Visibility == Visibility.Visible) != enabled ||
                    AutomationProperties.GetAcceleratorKey(menu.Input) != shortcut ||
                    AutomationProperties.GetAcceleratorKey(menu.Screenshot) != "Alt+S" ||
                    AutomationProperties.GetAcceleratorKey(menu.SilentOcr) != ocr)
                    throw new Exception("Stale selection state or shortcut in tray menu");
                if (index == 0)
                {
                    CheckPositions(menu.Card.RenderSize);
                    if (render) SurfaceChecks.Capture(root, "TrayMenu-" + theme);
                }
                items[index].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                if (called != index) throw new Exception("Unexpected tray menu command");
            }
        }
    }

    private static void CheckPositions(Size size)
    {
        foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
        {
            var area = new Rect(-1920, -540, 1920, 1032);
            var inside = new Point(-340, 220);
            if (TrayMenu.Position(inside, area, size, scale).Bottom > inside.Y - 11 * scale)
                throw new Exception("The tray menu shadow covers the icon");
            foreach (var cursor in new[] { area.TopLeft, area.TopRight, area.BottomLeft, area.BottomRight,
                                            new Point(-120, area.Bottom + 40) })
            {
                var card = TrayMenu.Position(cursor, area, size, scale);
                if (!area.Contains(card) || card.Contains(cursor) || Math.Abs(card.Width - size.Width * scale) > .5 ||
                    (card.Top > cursor.Y) != (cursor.Y == area.Top))
                    throw new Exception("Tray menu did not fit next to the taskbar");
            }
        }
    }
}
