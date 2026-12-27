using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Easydict.Preferences;
using Easydict.UI;

namespace Easydict.Tests;

internal static class PreferencesChecks
{
    private static readonly string[] Names = ["General", "Services", "Translation", "Selection", "Screenshot"];

    internal static void Run(bool render)
    {
        foreach (string theme in new[] { "Light", "Dark" })
        {
            Theme.Apply(theme);
            var dialog = new SettingsWindow(new Settings { Theme = theme }, _ => throw new Exception("Unexpected write"));
            var root = dialog.Root;
            void Layout(double width, double height)
            {
                root.Width = width;
                root.Height = height;
                root.Measure(new Size(width, height));
                root.Arrange(new Rect(0, 0, width, height));
                root.UpdateLayout();
            }

            for (int index = 0; index < Names.Length; index++)
            {
                dialog.Tabs.SelectedIndex = index;
                Layout(dialog.Width, dialog.Height);
                var pages = (ScrollViewer)dialog.Tabs.Template.FindName("Pages", dialog.Tabs);
                if (pages.ScrollableHeight > 1 || dialog.Tabs.ActualWidth < 560)
                    throw new Exception($"Preferences layout {Names[index]}: overflow {pages.ScrollableHeight}, width {dialog.Tabs.ActualWidth} / {dialog.Width}");
                if (render) SurfaceChecks.Capture(root, "Settings-" + Names[index] + "-" + theme);
                Layout(450, 346);
                var bar = (ScrollBar)pages.Template.FindName("PART_VerticalScrollBar", pages);
                if (bar.ActualWidth > 12) throw new Exception($"Unexpected scrollbar width {bar.ActualWidth}");
                if (render && index == 0) SurfaceChecks.Capture(root, "Settings-Compact-" + theme);
                if (pages.ScrollableHeight == 0 || dialog.Done.ActualHeight < 20)
                    throw new Exception("Small work area must retain scrolling and confirmation");
            }
            var original = Application.Current.Resources["Panel"];
            dialog.Light.IsChecked = theme == "Dark";
            dialog.Dark.IsChecked = theme == "Light";
            if (original != Application.Current.Resources["Panel"] || dialog.Resources["Panel"] == null ||
                original.ToString() == dialog.Resources["Panel"].ToString())
                throw new Exception("Appearance should only preview in the dialog");
            dialog.Tabs.SelectedIndex = 3;
            dialog.Selection.IsChecked = false;
            Layout(dialog.Width, dialog.Height);
            if (dialog.Rules.Visibility != Visibility.Collapsed) throw new Exception("Inactive selection rules");
            dialog.Youdao.IsChecked = false;
            dialog.Done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (dialog.Tabs.SelectedIndex != 1 || string.IsNullOrEmpty(dialog.Error.Text))
                throw new Exception("Missing service validation");
            dialog.Close();
        }
    }

    public static void ShowDialog()
    {
        var original = new Settings { ApiKey = Guid.NewGuid().ToString("N"), Hotkey = "Alt+G",
            StartAtLogin = true, FollowMouse = true, PanelWidth = 511, Theme = "Dark" };
        Settings? saved = null;
        var dialog = new SettingsWindow(original, settings => saved = settings)
            { Opacity = 0, ShowActivated = false };
        dialog.Loaded += (_, _) => dialog.Dispatcher.InvokeAsync(() =>
        {
            dialog.Scale.Value = 4;
            dialog.Tabs.SelectedIndex = 1;
            dialog.Youdao.IsChecked = false;
            dialog.Tabs.SelectedIndex = 2;
            dialog.AutoPaste.IsChecked = true;
            dialog.AutoCopy.IsChecked = true;
            dialog.Tabs.SelectedIndex = 3;
            dialog.NoEnglish.IsChecked = true;
            dialog.Minimum.Value = 15;
            dialog.Tabs.SelectedIndex = 4;
            dialog.ScreenshotKey.Text = "Alt+E";
            dialog.OcrKey.Text = "";
            dialog.QueryOcr.IsChecked = false;
            dialog.CopyOcr.IsChecked = true;
            dialog.Done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (dialog.IsVisible) dialog.Close();
        }, DispatcherPriority.Loaded);
        var expected = original with { FontSizeIndex = 4, YoudaoEnabled = false, AutoQueryPastedText = true,
            AutoCopyFirst = true, ExcludeEnglish = true, MinSelectionLength = 15, ScreenshotHotkey = "Alt+E",
            OcrHotkey = "", AutoQueryOcrText = false, AutoCopyOcrText = true };
        if (dialog.ShowDialog() != true || saved != expected) throw new Exception("Preferences did not round-trip");
        var cancel = new SettingsWindow(original, _ => throw new Exception("Cancel wrote changes"))
            { Opacity = 0, ShowActivated = false };
        cancel.Loaded += (_, _) => cancel.Dispatcher.InvokeAsync(() => { cancel.AutoPaste.IsChecked = true; cancel.Close(); });
        if (cancel.ShowDialog() == true) throw new Exception("Cancel unexpectedly accepted changes");
        Console.WriteLine("Preferences validation, save and cancel passed");
    }
}
