using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using System.Windows.Threading;
using Easydict.Preferences;
using Easydict.UI;
using Easydict.Updates;
using Velopack.Locators;

namespace Easydict.Tests;

internal static class PreferencesChecks
{
    private static readonly string[] Names = ["General", "Services", "Translation", "Selection", "Screenshot"];
    private static AppUpdater PreviewUpdates() =>
        new(locator: new TestVelopackLocator(ReleaseSource.PackageId, "0.3.5", "unused"));

    internal static void Run(bool render)
    {
        using var updates = PreviewUpdates();
        foreach (string theme in new[] { "Light", "Dark" })
        {
            Theme.Apply(theme);
            var dialog = new SettingsWindow(new Settings { Theme = theme }, _ => throw new Exception("Unexpected write"), updates);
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
                if (index == 0) CheckFontStops(dialog, render ? theme : null);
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

    private static void CheckFontStops(SettingsWindow dialog, string? capture = null)
    {
        var slider = dialog.Scale;
        var stops = dialog.ScaleStops;
        var track = (Track)slider.Template.FindName("PART_Track", slider);
        if (stops.IsHitTestVisible || stops.Children.Count != 3 || slider.Minimum != 0 || slider.Maximum != 4 ||
            !slider.IsSnapToTickEnabled || !slider.IsMoveToPointEnabled || slider.TickFrequency != 1)
            throw new Exception("Expected five font sizes with three interior dots");

        double original = slider.Value;
        slider.Value = slider.Minimum;
        for (int i = 0; i < 5; i++)
        {
            if (i > 0) Slider.IncreaseSmall.Execute(null, slider);
            slider.UpdateLayout();
            var thumb = track.Thumb;
            var actual = thumb.TranslatePoint(new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2), track);
            if (slider.Value != i || Math.Round(track.ValueFromPoint(actual)) != i)
                throw new Exception($"Font size {i} is unreachable");

            // The 4 DIP rail must keep a continuous outer edge on both sides.
            for (int j = 0; j < stops.Children.Count; j++)
            {
                var mark = (Ellipse)stops.Children[j];
                var center = mark.TranslatePoint(new Point(mark.ActualWidth / 2, mark.ActualHeight / 2), track);
                var top = mark.TranslatePoint(new Point(), track).Y - track.ActualHeight / 2;
                bool selected = i == j + 1;
                if (selected && (center - actual).Length > 1)
                    throw new Exception($"Font size dot {j} is not aligned with its thumb position");
                if (mark.Visibility != (selected ? Visibility.Hidden : Visibility.Visible) ||
                    mark.ActualHeight <= 0 || top <= -2 || top + mark.ActualHeight >= 2)
                    throw new Exception($"Font size dot {j} must stay inside the rail and off the thumb");
            }
            if (i == 2 && capture != null) SurfaceChecks.Capture(dialog.Root, "Settings-Font-" + capture);
        }
        slider.Value = original;
        slider.UpdateLayout();
    }

    public static void ShowDialog()
    {
        using var updates = PreviewUpdates();
        var original = new Settings { ApiKey = Guid.NewGuid().ToString("N"), Hotkey = "Alt+G",
            StartAtLogin = true, FollowMouse = true, PanelWidth = 511, Theme = "Dark" };
        Settings? saved = null;
        var dialog = new SettingsWindow(original, settings => saved = settings, updates)
            { Opacity = 0, ShowActivated = false };
        dialog.Loaded += (_, _) => dialog.Dispatcher.InvokeAsync(() =>
        {
            CheckFontStops(dialog);
            dialog.AutoUpdates.IsChecked = false;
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
        var expected = original with { FontSizeIndex = 4, YoudaoEnabled = false, AutoQueryPastedText = true, AutoCheckUpdates = false,
            AutoCopyFirst = true, ExcludeEnglish = true, MinSelectionLength = 15, ScreenshotHotkey = "Alt+E",
            OcrHotkey = "", AutoQueryOcrText = false, AutoCopyOcrText = true };
        if (dialog.ShowDialog() != true || saved != expected) throw new Exception("Preferences did not round-trip");
        var cancel = new SettingsWindow(original, _ => throw new Exception("Cancel wrote changes"), updates)
            { Opacity = 0, ShowActivated = false };
        cancel.Loaded += (_, _) => cancel.Dispatcher.InvokeAsync(() => { cancel.AutoPaste.IsChecked = true; cancel.Close(); });
        if (cancel.ShowDialog() == true) throw new Exception("Cancel unexpectedly accepted changes");
        Console.WriteLine("Preferences validation, save and cancel passed");
    }
}
