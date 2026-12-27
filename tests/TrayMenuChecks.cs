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
            for (int index = 0; index < 5; index++)
            {
                bool enabled = index % 2 == 0;
                string shortcut = enabled ? "Ctrl+Alt+T" : "Ctrl+Alt+Shift+F24";
                bool closed = false;
                int called = -1;
                Action Record(int action) => () =>
                {
                    if (!closed || called != -1) throw new Exception("Menu action must run once after dismissal");
                    called = action;
                };
                var menu = new TrayMenu(shortcut, enabled, Record(0), Record(1), Record(2), Record(3), Record(4));
                menu.Closed += (_, _) => closed = true;
                var root = menu.Root;
                root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                root.Arrange(new Rect(new Point(), root.DesiredSize));
                root.UpdateLayout();
                var items = menu.Rows.Children.OfType<ButtonBase>().ToArray();
                if (items.Length != 5 || menu.WindowStyle != WindowStyle.None || menu.ShowInTaskbar ||
                    menu.Card.ActualWidth is < 220 or > 245 || menu.Card.ActualHeight is < 165 or > 205)
                    throw new Exception("Unexpected tray menu layout");
                var check = (Path)menu.Selection.Template.FindName("Check", menu.Selection);
                if ((check.Visibility == Visibility.Visible) != enabled ||
                    AutomationProperties.GetAcceleratorKey(menu.Input) != shortcut)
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
