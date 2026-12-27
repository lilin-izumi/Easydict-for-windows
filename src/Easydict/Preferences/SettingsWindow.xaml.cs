using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Easydict.UI;
using Screen = System.Windows.Forms.Screen;

namespace Easydict.Preferences;

// SettingsView.swift: preserve the tab order and keep pending edits until confirmation.
public partial class SettingsWindow : Window
{
    private readonly Settings _current;
    private readonly Action<Settings> _save;

    public SettingsWindow(Settings current, Action<Settings> save)
    {
        InitializeComponent();
        _current = current;
        _save = save;
        Hotkey.Text = current.Hotkey;
        ScreenshotKey.Text = current.ScreenshotHotkey;
        OcrKey.Text = current.OcrHotkey;
        QueryOcr.IsChecked = current.AutoQueryOcrText;
        CopyOcr.IsChecked = current.AutoCopyOcrText;
        Selection.IsChecked = current.SelectionEnabled;
        Scale.Value = current.FontSizeIndex;
        Scale.SizeChanged += (_, _) => UpdateScaleStops();
        Scale.ValueChanged += (_, _) => UpdateScaleStops();
        Minimum.Value = current.MinSelectionLength;
        NoEnglish.IsChecked = current.ExcludeEnglish;
        NoChinese.IsChecked = current.ExcludeChinese;
        AutoPaste.IsChecked = current.AutoQueryPastedText;
        AutoCopy.IsChecked = current.AutoCopyFirst;
        AtCursor.IsChecked = current.FollowMouse;
        AtRight.IsChecked = !current.FollowMouse;
        SystemTheme.IsChecked = current.Theme == "System";
        Dark.IsChecked = current.Theme == "Dark";
        Light.IsChecked = current.Theme == "Light";
        Startup.IsChecked = current.StartAtLogin;
        Youdao.IsChecked = current.YoudaoEnabled;
        Secret.Password = current.ApiKey;
        Model.Text = current.Model;
        SystemTheme.Checked += PreviewAppearance;
        Light.Checked += PreviewAppearance;
        Dark.Checked += PreviewAppearance;
    }

    // Only the three intermediate sizes need dots. The thumb marks the current size.
    private void UpdateScaleStops()
    {
        if (Scale.Template?.FindName("PART_Track", Scale) is not Track { Thumb: { } thumb } track) return;
        double diameter = ScaleStops.Height;
        double travel = track.ActualWidth - thumb.ActualWidth;
        for (int i = 1; i < Scale.Maximum; i++)
        {
            if (ScaleStops.Children.Count < i)
                ScaleStops.Children.Add(new Ellipse { Width = diameter, Height = diameter });
            var dot = (Ellipse)ScaleStops.Children[i - 1];
            Canvas.SetLeft(dot, (thumb.ActualWidth - diameter) / 2 + travel * i / Scale.Maximum);
            dot.Visibility = i == Scale.Value ? Visibility.Hidden : Visibility.Visible;
            if (i < Scale.Value) dot.Fill = Brushes.White;
            else dot.SetResourceReference(Shape.FillProperty, "Faint");
        }
    }

    private string Appearance => Dark.IsChecked == true ? "Dark" : Light.IsChecked == true ? "Light" : "System";

    // Keep the preview local to this dialog. Cancelling leaves the query panel untouched.
    private void PreviewAppearance(object sender, RoutedEventArgs e) => Theme.Apply(Appearance, Resources);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        LimitToWorkArea(VisualTreeHelper.GetDpi(this));
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        LimitToWorkArea(newDpi);
    }

    private void LimitToWorkArea(DpiScale dpi)
    {
        var screen = Screen.FromHandle(new WindowInteropHelper(this).Handle);
        MaxWidth = screen.WorkingArea.Width / dpi.DpiScaleX - 8;
        MaxHeight = screen.WorkingArea.Height / dpi.DpiScaleY * .88;
    }

    private void MoveWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && e.OriginalSource == sender) DragMove();
    }

    private void PageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender == e.OriginalSource && sender is TabControl tabs &&
            tabs.Template?.FindName("Pages", tabs) is ScrollViewer pages)
            pages.ScrollToTop();
    }

    // Registered keys arrive as WM_HOTKEY, not as a TextBox KeyDown.
    internal void RecordRegisteredShortcut(string shortcut)
    {
        if (Keyboard.FocusedElement is TextBox box && (box == Hotkey || box == ScreenshotKey || box == OcrKey))
        {
            Error.Text = "";
            box.Text = shortcut;
        }
    }

    private void RecordShortcut(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Tab or Key.Escape or Key.Enter) return;
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;

        var box = (TextBox)sender;
        if (key is Key.Back or Key.Delete)
        {
            Error.Text = "";
            box.Clear();
            return;
        }
        var mods = Keyboard.Modifiers;
        bool function = key is >= Key.F1 and <= Key.F24;
        bool letterOrDigit = key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9;
        if (mods.HasFlag(ModifierKeys.Windows) ||
            (!function && (!letterOrDigit || (mods & (ModifierKeys.Control | ModifierKeys.Alt)) == 0)))
        {
            Error.Text = "请按下 Ctrl 或 Alt 与字母、数字的组合，或使用功能键";
            return;
        }

        Error.Text = "";
        box.Text = (mods.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") +
                      (mods.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") +
                      (mods.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") +
                      (key is >= Key.D0 and <= Key.D9 ? (key - Key.D0).ToString() : key.ToString());
    }

    private void KeyChanged(object sender, RoutedEventArgs e)
    {
        using var key = Secret.SecurePassword;
        Placeholder.Visibility = key.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Save(object sender, RoutedEventArgs e)
    {
        string apiKey = Secret.Password.Trim();
        if (Youdao.IsChecked != true && apiKey.Length == 0)
        {
            Tabs.SelectedIndex = 1;
            Error.Text = "请至少启用一项服务";
            return;
        }

        try
        {
            _save(_current with
            {
                Hotkey = Hotkey.Text,
                ScreenshotHotkey = ScreenshotKey.Text,
                OcrHotkey = OcrKey.Text,
                AutoQueryOcrText = QueryOcr.IsChecked == true,
                AutoCopyOcrText = CopyOcr.IsChecked == true,
                SelectionEnabled = Selection.IsChecked == true,
                FontSizeIndex = (int)Scale.Value,
                MinSelectionLength = (int)Minimum.Value,
                ExcludeEnglish = NoEnglish.IsChecked == true,
                ExcludeChinese = NoChinese.IsChecked == true,
                AutoQueryPastedText = AutoPaste.IsChecked == true,
                AutoCopyFirst = AutoCopy.IsChecked == true,
                FollowMouse = AtCursor.IsChecked == true,
                Theme = Appearance,
                StartAtLogin = Startup.IsChecked == true,
                YoudaoEnabled = Youdao.IsChecked == true,
                ApiKey = apiKey,
                Model = string.IsNullOrWhiteSpace(Model.Text) ? new Settings().Model : Model.Text.Trim()
            });
        }
        catch (InvalidOperationException exception)
        {
            Error.Text = exception.Message;
            return;
        }
        DialogResult = true;
    }
}
