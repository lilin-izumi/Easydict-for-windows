using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Easydict.Platform;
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
            var surface = ((SolidColorBrush)Application.Current.Resources["Input"]).Color;
            var accentText = ((SolidColorBrush)Application.Current.Resources["AccentText"]).Color;
            if (Theme.Contrast(accentText, surface) < 4.5)
                throw new Exception($"AccentText contrast too low in {theme} theme");

            var saved = new Settings { Theme = theme };
            int writes = 0;
            var dialog = new SettingsWindow(saved, next =>
            {
                if (next == saved) throw new Exception("Redundant preferences write");
                if (saved.Theme != next.Theme) Theme.Apply(next.Theme);
                if (saved.FontSizeIndex != next.FontSizeIndex) Theme.SetFontSize(next.FontSizeIndex);
                saved = next;
                writes++;
            }, updates);
            var root = dialog.Root;
            void Layout(double width, double height)
            {
                root.Width = width;
                root.Height = height;
                root.Measure(new Size(width, height));
                root.Arrange(new Rect(0, 0, width, height));
                root.UpdateLayout();
            }

            void CheckSheetDividers(bool expected)
            {
                bool top = dialog.SheetHeader.BorderThickness.Bottom > 0 && dialog.SheetHeader.BorderBrush != null;
                bool bottom = dialog.SheetFooter.BorderThickness.Top > 0 && dialog.SheetFooter.BorderBrush != null;
                if (top != expected || bottom != expected)
                    throw new Exception($"Unexpected dividers for {dialog.SheetTitle.Text} ({theme})");
            }

            if (dialog.OpenUpdatesRow.Background != Brushes.Transparent)
                throw new Exception("General updates entry should be a plain chevron row");
            if (dialog.ValidateDeepSeek.IsEnabled || dialog.FetchModelsButton.IsEnabled)
                throw new Exception("DeepSeek validation and model fetch should be disabled when API key is empty");

            for (int index = 0; index < Names.Length; index++)
            {
                dialog.Tabs.SelectedIndex = index;
                Layout(dialog.Width, dialog.Height);
                if (index == 0 && writes != 0) throw new Exception("Opening preferences wrote settings");
                if (saved.SelectedTab != (string)dialog.Tabs.SelectedValue)
                    throw new Exception("Tab change was not saved");
                var pages = (ScrollViewer)dialog.Tabs.Template.FindName("Pages", dialog.Tabs);
                if (pages.ScrollableHeight > 1 || dialog.Tabs.ActualWidth < 560)
                    throw new Exception($"Preferences layout {Names[index]}: overflow {pages.ScrollableHeight}, width {dialog.Tabs.ActualWidth} / {dialog.Width}");
                if (render) SurfaceChecks.Capture(root, "Settings-" + Names[index] + "-" + theme);
                if (index == 0)
                {
                    CheckFontStops(dialog, render ? theme : null);
                    dialog.OpenUpdatesSheet();
                    Layout(dialog.Width, dialog.Height);
                    if (!dialog.IsSheetOpen || dialog.UpdatesSheetBody.Visibility != Visibility.Visible)
                        throw new Exception("Updates sheet did not open");
                    CheckSheetDividers(true);
                    if (render) SurfaceChecks.Capture(root, "Settings-Sheet-Updates-" + theme);
                    dialog.CloseSheet();
                }
                if (index == 1)
                {
                    if (dialog.NoConfigNotice.Visibility != Visibility.Visible ||
                        dialog.DeepSeekDetail.Visibility != Visibility.Collapsed)
                        throw new Exception("Default service detail should show no-config notice");
                    dialog.SelectService(Settings.DeepSeekServiceId);
                    Layout(dialog.Width, dialog.Height);
                    if (dialog.DeepSeekDetail.Visibility != Visibility.Visible ||
                        dialog.NoConfigNotice.Visibility != Visibility.Collapsed)
                        throw new Exception("Selecting DeepSeek did not display its configuration pane");
                    if (render) SurfaceChecks.Capture(root, "Settings-Services-DeepSeek-" + theme);
                    dialog.OpenRemoteModelsSheet(_ => System.Threading.Tasks.Task.FromResult(
                        new[] { "deepseek-flash", "deepseek-v4-pro", "deepseek-chat", "deepseek-reasoner" }));
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Layout(dialog.Width, dialog.Height);
                    CheckSheetDividers(false);
                    if (render) SurfaceChecks.Capture(root, "Settings-Sheet-Models-" + theme);
                    dialog.CloseSheet();
                    dialog.SelectService(Settings.YoudaoServiceId);
                }
                if (index == 2 && render && theme == "Light")
                {
                    dialog.OpenBehaviorSheet();
                    Layout(dialog.Width, dialog.Height);
                    SurfaceChecks.Capture(root, "Settings-Sheet-Behavior-" + theme);
                    dialog.CloseSheet();
                }
                if (index == 3 && render && theme == "Light")
                {
                    dialog.OpenIconConditionsSheet();
                    Layout(dialog.Width, dialog.Height);
                    SurfaceChecks.Capture(root, "Settings-Sheet-Conditions-" + theme);
                    dialog.CloseSheet();
                }
                if (index == 3)
                {
                    dialog.OpenCopyRow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Layout(dialog.Width, dialog.Height);
                    CheckSheetDividers(true);
                    if (dialog.SheetTitle.Text != "强制取词" || dialog.CopySheetBody.Visibility != Visibility.Visible ||
                        dialog.CopyMode.SelectedIndex != (int)SelectionCopyMode.Off ||
                        dialog.CopyAppsRow.Visibility != Visibility.Collapsed) throw new Exception("Copy must be opt-in");
                    dialog.CopyMode.SelectedIndex = (int)SelectionCopyMode.Shortcut;
                    Layout(dialog.Width, dialog.Height);
                    if (dialog.CopyAppsRow.Visibility != Visibility.Collapsed)
                        throw new Exception("Shortcut-only mode should hide application settings");
                    dialog.CopyMode.SelectedIndex = (int)SelectionCopyMode.Automatic;
                    dialog.CopyApps.Text = "Example.exe";
                    Layout(dialog.Width, dialog.Height);
                    if (dialog.CopyAppsRow.Visibility != Visibility.Visible || dialog.CopyApps.ActualWidth < 120)
                        throw new Exception("Application selector is inaccessible");
                    if (render) SurfaceChecks.Capture(root, "Settings-Sheet-Copy-" + theme);
                    dialog.CloseSheet();
                    Layout(dialog.Width, dialog.Height);
                    if (pages.ScrollableHeight > 1) throw new Exception("Selection settings overflowed");
                }
                Layout(450, 346);
                var bar = (ScrollBar)pages.Template.FindName("PART_VerticalScrollBar", pages);
                if (bar.ActualWidth > 12) throw new Exception($"Unexpected scrollbar width {bar.ActualWidth}");
                if (render && index == 0) SurfaceChecks.Capture(root, "Settings-Compact-" + theme);
                if (pages.ScrollableHeight == 0 || dialog.CloseButton.ActualHeight < 20)
                    throw new Exception("Small work area must retain scrolling and the close button");
            }

            var original = Application.Current.Resources["Panel"];
            (theme == "Light" ? dialog.Dark : dialog.Light).IsChecked = true;
            if (saved.Theme == theme || original.ToString() == Application.Current.Resources["Panel"].ToString() ||
                dialog.FindResource("Panel") != Application.Current.Resources["Panel"])
                throw new Exception("Appearance did not change globally");
            dialog.Tabs.SelectedIndex = 3;
            dialog.Selection.IsChecked = false;
            Layout(dialog.Width, dialog.Height);
            if (dialog.Rules.Visibility != Visibility.Collapsed || saved.SelectionEnabled)
                throw new Exception("Inactive selection rules");

            dialog.Tabs.SelectedIndex = 1;
            dialog.Youdao.IsChecked = false;
            if (!saved.YoudaoEnabled || dialog.Youdao.IsChecked != true || dialog.ServiceError.Text.Length == 0)
                throw new Exception("The last enabled service must be retained");
            dialog.SelectService(Settings.DeepSeekServiceId);
            dialog.Secret.Password = "sample-key";
            if (!dialog.ValidateDeepSeek.IsEnabled || !dialog.FetchModelsButton.IsEnabled)
                throw new Exception("DeepSeek validation and model fetch should enable once API key is filled");
            var merged = SettingsWindow.MergeRemoteModels(
                ["custom-local", "deepseek-flash", "deepseek-chat"],
                ["deepseek-flash", "deepseek-v4-pro", "deepseek-chat"],
                new System.Collections.Generic.HashSet<string>(["deepseek-flash", "deepseek-v4-pro"]));
            if (string.Join(",", merged) != "custom-local,deepseek-flash,deepseek-v4-pro")
                throw new Exception("Remote model merge did not preserve manual models and selection");
            dialog.Close();
        }
        CheckImmediateChanges(updates);
    }

    private static void CheckImmediateChanges(AppUpdater updates)
    {
        var saved = new Settings { SelectedTab = "obsolete" };
        bool reject = false;
        int writes = 0;
        var dialog = new SettingsWindow(saved, next =>
        {
            if (reject) throw new InvalidOperationException("模拟保存失败");
            saved = next;
            writes++;
        }, updates);
        if (dialog.Tabs.SelectedIndex != 0 || writes != 0) throw new Exception("Unknown tab did not fall back silently");

        dialog.Scale.Value = 3;
        if (saved.FontSizeIndex != 3 || writes != 1) throw new Exception("Font change was not applied once");
        reject = true;
        dialog.Startup.IsChecked = true;
        dialog.Scale.Value = 1;
        dialog.Dark.IsChecked = true;
        if (dialog.Startup.IsChecked != false || dialog.Scale.Value != 3 || dialog.SystemTheme.IsChecked != true ||
            dialog.GeneralError.Text.Length == 0 || saved.FontSizeIndex != 3 || writes != 1)
            throw new Exception("Failed changes must restore only the affected controls");
        reject = false;
        dialog.Startup.IsChecked = true;
        if (!saved.StartAtLogin || dialog.GeneralError.Text.Length != 0) throw new Exception("Failed to retry startup change");
        dialog.Tabs.SelectedIndex = 2;
        dialog.Hotkey.Text = "Alt+H";
        reject = true;
        dialog.Hotkey.Text = "Alt+D";
        if (saved.Hotkey != "Alt+H" || dialog.Hotkey.Text != "Alt+H" || dialog.ShortcutError.Text.Length == 0)
            throw new Exception("Shortcut failure did not restore previous binding");
        reject = false;
        dialog.Hotkey.Clear();
        if (saved.Hotkey.Length != 0 || !saved.StartAtLogin) throw new Exception("Shortcut clearing lost another edit");

        dialog.OpenWindowDisplaySheet();
        dialog.AtCursor.IsChecked = true;
        if (!saved.FollowMouse) throw new Exception("Placement waited for sheet dismissal");
        dialog.CloseSheet();
        dialog.Tabs.SelectedIndex = 1;
        dialog.Bing.IsChecked = true;
        dialog.MoveService(Settings.BingServiceId, -1);
        if (!saved.BingEnabled || saved.ServiceOrder != "Bing,Youdao,Google,DeepSeek")
            throw new Exception("Service order or toggle was not applied");
        reject = true;
        dialog.MoveService(Settings.BingServiceId, 1);
        reject = false;
        dialog.ReorderService(Settings.DeepSeekServiceId, 1);
        if (saved.ServiceOrder != "Bing,DeepSeek,Youdao,Google") throw new Exception("Uncommitted order leaked into next edit");

        dialog.SelectService(Settings.DeepSeekServiceId);
        int beforeTyping = writes;
        dialog.Secret.Password = Guid.NewGuid().ToString("N");
        dialog.SupportedModels.Text = "man";
        dialog.SupportedModels.Text = "manual, remote-a";
        if (writes != beforeTyping) throw new Exception("Text edits were saved per keystroke");
        dialog.Google.IsChecked = true;
        if (saved.ApiKey.Length != 0 || saved.SupportedModels != Settings.DefaultSupportedModels)
            throw new Exception("Unrelated toggle saved a partial service edit");
        dialog.SelectService(Settings.BingServiceId);
        if (saved.ApiKey != dialog.Secret.Password || saved.Model != "manual" || saved.SupportedModels != "manual, remote-a")
            throw new Exception("Service change lost text edits");

        dialog.SelectService(Settings.DeepSeekServiceId);
        void PickModels()
        {
            dialog.OpenRemoteModelsSheet(_ => System.Threading.Tasks.Task.FromResult(new[] { "remote-a", "remote-b" }));
            ((CheckBox)dialog.RemoteModelsList.Children[0]).IsChecked = false;
            ((CheckBox)dialog.RemoteModelsList.Children[2]).IsChecked = true;
        }
        PickModels();
        dialog.SheetCancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (saved.SupportedModels != "manual, remote-a") throw new Exception("Cancelled model edits were applied");
        PickModels();
        dialog.SheetDone.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (saved.SupportedModels != "manual, remote-b" || saved.Model != "manual" || dialog.IsSheetOpen)
            throw new Exception("Confirmed model edits were not applied");

        dialog.OpenRemoteModelsSheet(_ => System.Threading.Tasks.Task.FromResult(new[] { "manual", "remote-b" }));
        dialog.RemoteModelsSelectAll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        reject = true;
        dialog.SheetDone.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!dialog.IsSheetOpen || dialog.SheetError.Text.Length == 0 || saved.Model != "manual" ||
            dialog.SupportedModels.Text != "manual, remote-b")
            throw new Exception("Failed model save should keep the picker open and the previous model active");
        reject = false;
        dialog.SheetDone.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (dialog.IsSheetOpen || saved.SupportedModels.Length != 0 || saved.Model.Length != 0 ||
            dialog.Model.Items.Count != 0 || dialog.ValidateDeepSeek.IsEnabled || !dialog.FetchModelsButton.IsEnabled)
            throw new Exception("Deselecting all models restored a default or disabled model discovery");
        dialog.SupportedModels.Text = "new-model";
        dialog.SelectService(Settings.BingServiceId);
        if (saved.Model != "new-model" || !dialog.ValidateDeepSeek.IsEnabled)
            throw new Exception("A newly added model was not selected after clearing the list");

        dialog.Tabs.SelectedIndex = 3;
        dialog.OpenCopyRow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        dialog.CopyMode.SelectedIndex = (int)SelectionCopyMode.Shortcut;
        dialog.CopyMode.SelectedIndex = (int)SelectionCopyMode.Automatic;
        dialog.CopyApps.Text = "*.exe";
        dialog.CloseSheet();
        if (saved.CopyMode != SelectionCopyMode.Shortcut || saved.AutoCopyApps.Length != 0 ||
            dialog.CopyMode.SelectedIndex != (int)SelectionCopyMode.Shortcut)
            throw new Exception("Invalid program list enabled automatic copying");
        dialog.Close();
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

    internal static void Input()
    {
        using var updates = PreviewUpdates();
        using var busy = new GlobalHotkeys((_, _) => throw new Exception("Unexpected shortcut"));
        using var keys = new GlobalHotkeys((_, _) => throw new Exception("Unexpected shortcut"));
        var bindings = new Settings
        {
            Hotkey = "Ctrl+Alt+Shift+F18", SelectHotkey = "Ctrl+Alt+Shift+F19", PasteboardHotkey = "",
            ScreenshotHotkey = "", OcrHotkey = "", SelectedTab = "translation"
        };
        busy.Register(bindings with { Hotkey = "Ctrl+Alt+Shift+F20", SelectHotkey = "Ctrl+Alt+Shift+F21" });
        var saved = bindings with { OcrHotkey = "Ctrl+Alt+Shift+F21" };
        int conflicts = 0;
        keys.Register(saved, _ => conflicts++);
        if (conflicts != 1) throw new Exception("Expected one occupied shortcut at startup");
        var dialog = new SettingsWindow(saved, next =>
        {
            keys.Register(next, previous: saved);
            saved = next;
        }, updates) { Opacity = 0 };
        dialog.Loaded += (_, _) => dialog.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            dialog.Hotkey.Focus();
            dialog.RecordRegisteredShortcut(bindings.SelectHotkey);
            if (dialog.Hotkey.Text != bindings.Hotkey || dialog.ShortcutError.Text.Length == 0)
                throw new Exception("Duplicate shortcut was accepted");
            dialog.Hotkey.Text = "Ctrl+Alt+Shift+F20";
            if (dialog.Hotkey.Text != bindings.Hotkey || keys.Registered(Shortcut.Input) != bindings.Hotkey)
                throw new Exception("Occupied shortcut displaced active binding");
            dialog.Hotkey.Text = "Ctrl+Alt+Shift+F22";
            if (keys.Registered(Shortcut.Input) != dialog.Hotkey.Text || dialog.ShortcutError.Text.Length != 0 ||
                keys.Registered(Shortcut.SilentOcr) != "") throw new Exception("Shortcut was not registered immediately");

            dialog.Tabs.SelectedIndex = 1;
            dialog.SelectService(Settings.DeepSeekServiceId);
            dialog.UpdateLayout();
            if (!dialog.Secret.Focus()) throw new Exception("Cannot focus credential field");
            dialog.Secret.Password = Guid.NewGuid().ToString("N");
            if (saved.ApiKey.Length != 0) throw new Exception("Secret saved before edit ended");
            dialog.SupportedModels.Focus();
            if (saved.ApiKey != dialog.Secret.Password) throw new Exception("Losing focus did not save key");
            dialog.SupportedModels.Text = "local";
            PreviewKey(dialog, Key.Enter);
            if (saved.Model != "local" || !dialog.SupportedModels.IsKeyboardFocused)
                throw new Exception("Enter did not apply a service edit in place");
            dialog.SupportedModels.Text = "local, manual";
            dialog.SupportedModels.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            if (!dialog.FetchModelsButton.IsKeyboardFocused || saved.SupportedModels != "local, manual")
                throw new Exception("Tabbing to the model action left an edit pending");
            dialog.OpenRemoteModelsSheet(_ => System.Threading.Tasks.Task.FromResult(new[] { "local", "remote" }));
            dialog.UpdateLayout();
            if (!dialog.RemoteModelsSearch.IsKeyboardFocused || !dialog.SheetDone.IsDefault)
                throw new Exception("Loaded model picker did not focus search with confirmation as default");
            dialog.RemoteModelsSelectAll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PreviewKey(dialog, Key.Escape);
            if (dialog.IsSheetOpen || saved.SupportedModels != "local, manual")
                throw new Exception("Escape should discard only pending remote model choices");
            dialog.SupportedModels.Focus();
            dialog.SupportedModels.Text = "local, custom";
            dialog.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        dialog.ShowDialog();
        if (saved.SupportedModels != "local, custom" || saved.Model != "local")
            throw new Exception("Close button lost pending model changes");
        CheckLookupFocus(updates);
        Console.WriteLine("Live shortcut conflicts, field focus and close passed");
    }

    private static void PreviewKey(Window window, Key key) =>
        window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!,
            Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    private static void CheckLookupFocus(AppUpdater updates)
    {
        var owner = new Window { Opacity = 0, ShowInTaskbar = false };
        var source = new Window { Opacity = 0, ShowInTaskbar = false };
        owner.Show();
        var dialog = new SettingsWindow(new Settings(), _ => throw new Exception("Unexpected write"), updates)
            { Owner = owner, Opacity = 0 };
        dialog.Loaded += (_, _) => dialog.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (dialog.TryCloseForLookup()) throw new Exception("Lookup interrupted active settings");
            dialog.OpenBehaviorSheet();
            source.Show();
            source.Activate();
            dialog.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (!source.IsActive || dialog.TryCloseForLookup()) throw new Exception("Lookup interrupted sheet");
                dialog.CloseSheet();
                if (!dialog.TryCloseForLookup() || !source.IsActive)
                    throw new Exception("Background settings stole lookup focus");
            }));
        }));
        try
        {
            dialog.ShowDialog();
            if (!source.IsActive || !owner.IsEnabled) throw new Exception("Modal owner did not resume cleanly");
        }
        finally { source.Close(); owner.Close(); }
    }

    public static void ShowDialog()
    {
        using var updates = PreviewUpdates();
        var original = new Settings
        {
            ApiKey = Guid.NewGuid().ToString("N"), Hotkey = "Alt+G",
            StartAtLogin = true, FollowMouse = true, PanelWidth = 511, Theme = "Dark",
            DeepSeekEnabled = true
        };
        Settings? saved = null;
        var dialog = new SettingsWindow(original, settings => saved = settings, updates)
            { Opacity = 0, ShowActivated = false };
        dialog.Loaded += (_, _) => dialog.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            CheckFontStops(dialog);
            dialog.OpenUpdatesSheet();
            dialog.AutoUpdates.IsChecked = false;
            dialog.CloseSheet();
            dialog.Scale.Value = 4;
            dialog.Tabs.SelectedIndex = 1;
            dialog.Youdao.IsChecked = false;
            dialog.Bing.IsChecked = true;
            dialog.Google.IsChecked = true;
            dialog.DeepSeek.IsChecked = true;
            dialog.ReorderService(Settings.DeepSeekServiceId, 2);
            dialog.SelectService(Settings.DeepSeekServiceId);
            dialog.SupportedModels.Text = "deepseek-flash, deepseek-v4-pro, deepseek-chat";
            dialog.Model.SelectedItem = "deepseek-v4-pro";
            dialog.Tabs.SelectedIndex = 2;
            dialog.SelectKey.Text = "Alt+Q";
            dialog.PasteboardKey.Text = "Alt+V";
            dialog.OpenBehaviorSheet();
            dialog.AutoPaste.IsChecked = true;
            dialog.AutoCopy.IsChecked = true;
            dialog.ReplaceNewline.IsChecked = true;
            dialog.RemoveComments.IsChecked = false;
            dialog.SplitWords.IsChecked = false;
            dialog.CloseSheet();
            dialog.Tabs.SelectedIndex = 3;
            dialog.AutoQuerySelection.IsChecked = false;
            dialog.ClickToQuery.IsChecked = true;
            dialog.OpenCopyRow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            dialog.CopyMode.SelectedIndex = (int)SelectionCopyMode.Automatic;
            dialog.CopyApps.Text = "*.exe";
            if (dialog.CopySheetBody.Visibility != Visibility.Visible || !dialog.IsSheetOpen)
                throw new Exception("Missing copy sheet");
            if (Settings.ValidApplicationName("*.exe")) throw new Exception("Wildcard matched a process");
            dialog.SheetDone.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!dialog.IsSheetOpen) throw new Exception("Invalid application dismissed sheet");
            if (dialog.CopyError.Visibility != Visibility.Visible) throw new Exception("Missing validation error");
            dialog.CopyApps.Text = "Example.exe，example.exe; Reader.exe";
            dialog.SheetDone.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (dialog.IsSheetOpen) throw new Exception("Copy sheet did not close");
            dialog.OpenIconConditionsSheet();
            dialog.NoEnglish.IsChecked = true;
            dialog.Minimum.Value = 15;
            dialog.CloseSheet();
            dialog.Tabs.SelectedIndex = 4;
            dialog.ScreenshotKey.Text = "Alt+E";
            dialog.OcrKey.Text = "";
            dialog.QueryOcr.IsChecked = false;
            dialog.CopyOcr.IsChecked = true;
            if (saved?.AutoQueryOcrText != false || !saved.AutoCopyOcrText)
                throw new Exception("OCR changes waited for the window to close");
            dialog.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        var expected = original with
        {
            FontSizeIndex = 4, YoudaoEnabled = false, BingEnabled = true, GoogleEnabled = true, DeepSeekEnabled = true,
            ServiceOrder = "Youdao,Bing,DeepSeek,Google", Model = "deepseek-v4-pro",
            SupportedModels = "deepseek-flash, deepseek-v4-pro, deepseek-chat",
            SelectHotkey = "Alt+Q", PasteboardHotkey = "Alt+V",
            AutoQueryPastedText = true, AutoCheckUpdates = false, AutoCopyFirst = true,
            ReplaceNewlineWithSpace = true, RemoveCodeComments = false, AutoSplitWords = false,
            AutoQuerySelectedText = false, ClickQuery = true,
            CopyMode = SelectionCopyMode.Automatic, AutoCopyApps = "Example.exe, Reader.exe",
            ExcludeEnglish = true, MinSelectionLength = 15, ScreenshotHotkey = "Alt+E",
            OcrHotkey = "", AutoQueryOcrText = false, AutoCopyOcrText = true, SelectedTab = "screenshot"
        };
        dialog.ShowDialog();
        if (saved != expected) throw new Exception("Preferences did not round-trip");
        var reopened = new SettingsWindow(saved, next => saved = next, updates)
            { Opacity = 0, ShowActivated = false };
        reopened.Loaded += (_, _) => reopened.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (reopened.Tabs.SelectedIndex != 4) throw new Exception("Last tab not restored");
            reopened.Tabs.SelectedIndex = 2;
            reopened.OpenBehaviorSheet();
            reopened.AutoPaste.IsChecked = false;
            PreviewKey(reopened, Key.Escape);
            if (!reopened.IsVisible || reopened.IsSheetOpen || saved.AutoQueryPastedText)
                throw new Exception("Escape should dismiss only the sheet and keep changes");
            reopened.Tabs.SelectedIndex = 1;
            reopened.SelectService(Settings.DeepSeekServiceId);
            reopened.Secret.Password = "";
            PreviewKey(reopened, Key.Escape);
        }));
        reopened.ShowDialog();
        if (saved.ApiKey.Length != 0 || saved.SelectedTab != "service")
            throw new Exception("Closing lost the last edit");
        Console.WriteLine("Preferences immediate changes, persistence and Escape passed");
    }
}
