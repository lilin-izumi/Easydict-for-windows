using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Windows.Threading;
using Easydict.Selection;
using Easydict.UI;

namespace Easydict.Tests;

internal static class TrayMenuChecks
{
    internal static void Run(bool render)
    {
        foreach (var theme in new[] { "Light", "Dark" })
        {
            Theme.Apply(theme);
            for (int index = 0; index < 8; index++)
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
                string paste = enabled ? "Alt+V" : "";
                var menu = new TrayMenu(enabled, (shortcut, Record(0)), (paste, Record(1)), Record(2),
                    ("Alt+S", Record(3)), (ocr, Record(4)), Record(5), Record(6), Record(7),
                    enabled ? null : "0.10.0");
                menu.Closed += (_, _) => closed = true;
                var root = menu.Root;
                root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                root.Arrange(new Rect(new Point(), root.DesiredSize));
                root.UpdateLayout();
                var items = menu.Rows.Children.OfType<ButtonBase>().ToArray();
                if (items.Length != 8 || menu.WindowStyle != WindowStyle.None || menu.ShowInTaskbar ||
                    menu.Card.ActualWidth is < 220 or > 300 || menu.Card.ActualHeight is < 272 or > 308 ||
                    menu.Updates.Content.ToString() != (enabled ? "检查更新" : "检查更新   v0.10.0"))
                    throw new Exception("Unexpected tray menu layout");
                var check = (Path)menu.Selection.Template.FindName("Check", menu.Selection);
                if ((check.Visibility == Visibility.Visible) != enabled ||
                    AutomationProperties.GetAcceleratorKey(menu.Input) != shortcut ||
                    AutomationProperties.GetAcceleratorKey(menu.Paste) != paste ||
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

    // Use real menu windows with synthetic raw button packets. Never click
    // another application or move the user's pointer.
    internal static void Input()
    {
        static void Flush() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        static void Send(ushort flags, Point at) =>
            MouseInput.DispatchButtons(flags, at, Environment.TickCount64);
        int commands = 0;
        void RunCommand() => commands++;
        TrayMenu Open(bool selection)
        {
            var menu = new TrayMenu(selection, ("Alt+A", RunCommand), ("", RunCommand), RunCommand,
                ("Alt+S", RunCommand), ("Alt+Shift+S", RunCommand), RunCommand, RunCommand, RunCommand) { Opacity = 0 };
            menu.ShowAtCursor();
            Flush();
            if (!menu.IsVisible || !menu.IsActive) throw new Exception("Tray menu failed to open");
            return menu;
        }

        foreach (bool enabled in new[] { false, true })
        {
            int received = 0;
            using var listener = enabled ? new MouseInput((_, _, _) => received++) : null;
            foreach (ushort button in new ushort[] { 1, 4, 16, 64, 256 })
            {
                var menu = Open(enabled);
                var outside = menu.Card.PointToScreen(new Point(-50, -50));
                Send(button, menu.Input.PointToScreen(new Point(12, 12)));
                Send(8, outside); // Right button up, including the click that opened the menu.
                Send(0x400, outside); // Wheel.
                Flush();
                if (!menu.IsVisible) throw new Exception("A click inside, release or wheel dismissed the menu");

                Send(button, outside);
                Flush();
                if (menu.IsVisible || commands != 0)
                    throw new Exception("Outside press without deactivation must only close the menu");
            }
            var previous = Open(enabled);
            var shadow = previous.Card.PointToScreen(new Point(-4, 20));
            Send(4, shadow);
            previous.Close();
            var replacement = Open(enabled);
            Send(1, replacement.Card.PointToScreen(new Point(-4, 20)));
            Flush();
            if (replacement.IsVisible || commands != 0)
                throw new Exception("The tray shadow should count as outside");

            int count = received;
            Send(1, shadow);
            Flush();
            if (enabled && received != count + 1)
                throw new Exception("Closing a tray menu stopped the selection listener");

            var escape = Open(enabled);
            escape.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(escape)!,
                Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            if (escape.IsVisible || commands != 0) throw new Exception("Escape must only close the menu");
        }

        var active = Open(false);
        var other = new Window { Width = 20, Height = 20, ShowInTaskbar = false, Opacity = 0 };
        try
        {
            other.Show();
            other.Activate();
            Flush();
            if (active.IsVisible || commands != 0) throw new Exception("Switching windows left the tray menu open");
        }
        finally { other.Close(); }
        Console.WriteLine("Tray outside presses, shared mouse input, reopen, Escape and focus loss passed");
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
