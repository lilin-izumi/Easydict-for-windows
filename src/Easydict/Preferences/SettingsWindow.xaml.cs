using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Easydict.UI;
using Easydict.Updates;
using Screen = System.Windows.Forms.Screen;

namespace Easydict.Preferences;

// SettingsView.swift: preserve the tab order and keep pending edits until confirmation.
public partial class SettingsWindow : Window
{
    private readonly Settings _current;
    private readonly Action<Settings> _save;
    private readonly AppUpdater _updates;
    internal bool RestartRequested { get; private set; }

    internal SettingsWindow(Settings current, Action<Settings> save, AppUpdater updates)
    {
        InitializeComponent();
        _current = current;
        _save = save;
        _updates = updates;
        AutoUpdates.IsChecked = current.AutoCheckUpdates;
        if (!updates.IsInstalled) AutoUpdates.Content = "自动检查应用更新（仅安装版和便携版）";
        LocalVersion.Text = $"当前版本 {_updates.VersionText}";
        _updates.Changed += ShowUpdateState;
        Closed += (_, _) => _updates.Changed -= ShowUpdateState;
        ShowUpdateState();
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

    internal void CheckUpdates()
    {
        UpdateAction.BringIntoView();
        _ = _updates.CheckAsync();
    }

    private void ShowUpdateState()
    {
        string? version = _updates.AvailableVersion;
        var state = _updates.State;
        (UpdateStatus.Text, UpdateAction.Content) = state switch
        {
            UpdateState.Checking => ("正在检查更新…", "立即检查"),
            UpdateState.Current => ("已是最新版本", "立即检查"),
            UpdateState.CheckFailed => (_updates.CheckError, "重试"),
            UpdateState.Available => ($"发现新版本 {version}", _updates.IsInstalled ? "下载更新" : "前往下载"),
            UpdateState.Downloading => ($"正在下载更新  {_updates.Percent}%", "取消下载"),
            UpdateState.DownloadFailed => ("下载或验证失败", "重新下载"),
            UpdateState.Ready => ($"已下载 {version}", "安装并重启"),
            _ => ("检查更新", "立即检查")
        };
        UpdateAction.IsEnabled = state != UpdateState.Checking;
        UpdateAction.ToolTip = state == UpdateState.Ready ? "保存设置，安装更新并重启 Easydict" : null;
        ReleasePage.Content = state == UpdateState.CheckFailed ? "发布页" : "更新说明";
        ReleasePage.Visibility = state is UpdateState.CheckFailed or UpdateState.DownloadFailed ||
            (_updates.IsInstalled && state is UpdateState.Available or UpdateState.Ready)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ViewRelease(object sender, RoutedEventArgs e)
    {
        string url = ReleaseSource.Releases;
        if (_updates.State != UpdateState.CheckFailed && _updates.AvailableVersion is { } version)
            url += "/tag/v" + version;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { Error.Text = "无法打开 GitHub 发布页"; }
    }

    private void RunUpdateAction(object sender, RoutedEventArgs e)
    {
        Error.Text = "";
        switch (_updates.State)
        {
            case UpdateState.Available:
            case UpdateState.DownloadFailed:
                if (_updates.IsInstalled) _ = _updates.DownloadAsync();
                else ViewRelease(sender, e);
                break;
            case UpdateState.Downloading:
                _updates.CancelDownload();
                break;
            case UpdateState.Ready:
                if (!TrySave()) return;
                try { _updates.InstallOnExit(); }
                catch { Error.Text = "无法启动更新程序，请从发布页下载"; return; }
                RestartRequested = true;
                DialogResult = true;
                break;
            default:
                CheckUpdates();
                break;
        }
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
        if (TrySave()) DialogResult = true;
    }

    private bool TrySave()
    {
        string apiKey = Secret.Password.Trim();
        if (Youdao.IsChecked != true && apiKey.Length == 0)
        {
            Tabs.SelectedIndex = 1;
            Error.Text = "请至少启用一项服务";
            return false;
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
                AutoCheckUpdates = AutoUpdates.IsChecked == true,
                YoudaoEnabled = Youdao.IsChecked == true,
                ApiKey = apiKey,
                Model = string.IsNullOrWhiteSpace(Model.Text) ? new Settings().Model : Model.Text.Trim()
            });
        }
        catch (InvalidOperationException exception)
        {
            Error.Text = exception.Message;
            return false;
        }
        return true;
    }
}
