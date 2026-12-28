using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Easydict.Capture;
using Microsoft.Win32;
using Easydict.Platform;
using Easydict.Preferences;
using Easydict.Selection;
using Easydict.UI;
using Easydict.Updates;
using Forms = System.Windows.Forms;

namespace Easydict;

public partial class App : Application
{
    private Settings _settings = new();
    private GlobalHotkeys _hotkeys = null!;
    private CaptureSession _capture = null!;
    private SelectionMonitor? _selection;
    private volatile int _selectionRevision;
    private QueryWindow _panel = null!;
    private readonly Speech _speech = new();
    private readonly AppUpdater _updates = new();
    private Forms.NotifyIcon? _tray;
    private string? _trayResource;
    private TrayMenu? _menu;
    private SettingsWindow? _dialog;
    private EventWaitHandle? _instance;
    private RegisteredWaitHandle? _activation;
    private bool _settingsDamaged;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instance = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Easydict-for-windows.Activate", out bool first);
        if (!first) { _instance.Set(); Shutdown(); return; }
        _activation = ThreadPool.RegisterWaitForSingleObject(_instance,
            (_,_) => Dispatcher.InvokeAsync(OpenInput), null, Timeout.Infinite, false);

        try { _settings = Settings.Load(); }
        catch
        {
            // A previous install may have explicitly opted out of a provider.
            _settingsDamaged = true;
            _settings = new Settings { SelectionEnabled = false, YoudaoEnabled = false };
        }
        Theme.Apply(_settings.Theme);
        Theme.SetFontSize(_settings.FontSizeIndex);
        _panel = new QueryWindow(() => _settings, OpenSettings, Read);
        MainWindow = _panel;
        _capture = new CaptureSession(SelectImage, (text, query) => _panel.Open(text, activate: true, autoQuery: query), Notify);
        _panel.CancelPendingOcr += _capture.CancelRecognition;
        _panel.WidthSaved += value =>
        {
            _settings = _settings with { PanelWidth = value };
            if (!_settingsDamaged)
                try { _settings.Save(); } catch { Notify("窗口宽度未能保存"); }
        };
        _panel.FontSizeChanged += delta =>
        {
            if (_settingsDamaged) return;
            var next = _settings with { FontSizeIndex = _settings.FontSizeIndex + delta };
            if (_settings.FontSizeIndex == next.FontSizeIndex) return;
            try { next.Save(); }
            catch { Notify("字体大小未能保存"); return; }
            _settings = next;
            Theme.SetFontSize(next.FontSizeIndex);
            _panel.FitHeight(false);
        };
        _hotkeys = new GlobalHotkeys(OnShortcut);
        SetUpTray();
        _updates.NewVersion += version =>
        {
            if (_dialog == null)
                _tray?.ShowBalloonTip(5000, "Easydict", $"发现新版本 {version}，请在托盘菜单中选择「检查更新」", Forms.ToolTipIcon.Info);
        };
        _updates.SetAutomatic(!_settingsDamaged && _settings.AutoCheckUpdates);
        if (_settingsDamaged) Notify("设置读取失败，请重新选择翻译服务");
        _hotkeys.Register(_settings, Notify);
        try { SetSelection(_settings.SelectionEnabled); }
        catch (Win32Exception) { Notify("无法启用划词，请在设置中重试"); }
        SystemEvents.UserPreferenceChanged += PreferenceChanged;
        if (Array.IndexOf(e.Args, "--background") < 0) OpenInput();
    }

    private void OnShortcut(Shortcut command, string key)
    {
        if (_dialog is { IsActive: true }) { _dialog.RecordRegisteredShortcut(key); return; }
        if (_capture.Selecting || !PrepareLookup()) return;
        switch (command)
        {
            case Shortcut.Input:
                if (_panel.IsVisible && _panel.IsActive && _panel.Surface.Editor.IsKeyboardFocusWithin) _panel.Dismiss();
                else OpenInput();
                break;
            case Shortcut.Select:
                _ = TranslateSelectedAsync();
                break;
            case Shortcut.Pasteboard:
                TranslateClipboard();
                break;
            default:
                CaptureText(command == Shortcut.SilentOcr);
                break;
        }
    }

    private void CancelSelection()
    {
        _selectionRevision++;
        _selection?.Dismiss();
    }

    private async Task TranslateSelectedAsync()
    {
        if (_settingsDamaged) { OpenSettings(); return; }
        _menu?.Close();
        CancelSelection();
        int revision = _selectionRevision;
        var foreground = MouseInput.Foreground;
        if (foreground == 0) { Notify("未读取到选中文本"); return; }
        bool Current() => revision == _selectionRevision && MouseInput.Foreground == foreground;
        long started = Environment.TickCount64;
        SelectionRead result;
        try
        {
            // Even when automatic selection is off, a click during a shortcut
            // read must cancel the pending copy and any late query.
            using var watch = new MouseInput((button, _, _) =>
            {
                if (button != MouseInput.Button.Up && revision == _selectionRevision) _selectionRevision++;
            });
            result = await SelectionWorkflow.ReadAsync(
                new(foreground, default, default, SelectionGesture.Shortcut), _settings, Current);
        }
        catch (Win32Exception)
        {
            result = await SelectionReader.ReadAsync(new(foreground, default, default, SelectionGesture.Shortcut), Current);
        }
        if (!Current() || _dialog != null || _panel.Exiting || _capture.Selecting) return;
        SelectionDiagnostics.Report(SelectionGesture.Shortcut, result.Status, started, result.Copied);
        if (result.Text is not { } text)
        {
            Notify(result.Status switch
            {
                SelectionStatus.ClipboardBusy => "剪贴板正忙，请重试",
                SelectionStatus.ClipboardUnsupported => "无法安全备份剪贴板，已跳过强制取词",
                SelectionStatus.RestoreFailed => "剪贴板恢复失败",
                _ => "未读取到选中文本"
            });
            return;
        }
        _capture.Cancel();
        _panel.Open(text, activate: true, autoQuery: _settings.AutoQuerySelectedText);
    }

    private void CaptureText(bool silent)
    {
        CancelSelection();
        if (_settingsDamaged && !silent) { OpenSettings(); return; }
        _menu?.Close();
        // Finish handling the tray click before taking the snapshot.
        Dispatcher.InvokeAsync(() =>
        {
            if (_dialog == null && !_panel.Exiting) _ = _capture.RunAsync(_settings, silent);
        });
    }

    private async Task<BitmapSource?> SelectImage(CancellationToken token)
    {
        _selection?.Dismiss();
        bool restore = _panel.BeforeCapture();
        try { return await RegionCapture.SelectAsync(token); }
        finally { if (restore) _panel.AfterCapture(); }
    }

    private void SetUpTray()
    {
        _tray = new Forms.NotifyIcon { Text = "Easydict" };
        UpdateTrayIcon();
        _tray.Visible = true;
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) OpenInput();
            if (e.Button != Forms.MouseButtons.Right) return;
            if (_dialog != null) { _dialog.Activate(); return; }
            _menu?.Close();
            _menu = new TrayMenu(_selection != null, (_hotkeys.Registered(Shortcut.Input), OpenInput),
                (_hotkeys.Registered(Shortcut.Pasteboard), TranslateClipboard), ToggleSelection,
                (_hotkeys.Registered(Shortcut.Screenshot), () => CaptureText(false)),
                (_hotkeys.Registered(Shortcut.SilentOcr), () => CaptureText(true)), OpenSettings,
                () => OpenSettings(checkUpdates: true), ExitApplication, _updates.AvailableVersion);
            _menu.Closed += (_, _) => _menu = null;
            _menu.ShowAtCursor();
        };
    }

    private void TranslateClipboard()
    {
        CancelSelection();
        if (_settingsDamaged) { OpenSettings(); return; }
        try
        {
            string text = TextActions.ReadClipboard();
            if (text.Length > 0)
            {
                _capture.Cancel();
                _panel.Open(text, activate: true);
            }
            else if (Clipboard.GetImage() is { } image)
            {
                image.Freeze();
                _ = _capture.RunAsync(_settings, silent: false, image);
            }
            else Notify("剪贴板中没有文本或图片");
        }
        catch (System.Runtime.InteropServices.COMException) { Notify("剪贴板正忙，请重试"); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            Notify("无法读取剪贴板图片");
        }
    }

    private void ToggleSelection()
    {
        if (_settingsDamaged) { OpenSettings(); return; }
        bool previous = _selection != null;
        var next = _settings with { SelectionEnabled = !previous };
        try
        {
            SetSelection(!previous);
            next.Save();
            _settings = next;
            if (previous) _panel.DismissPassive();
        }
        catch
        {
            try { SetSelection(previous); } catch (Win32Exception) { }
            Notify("无法更改划词设置，请在设置中重试");
        }
    }

    // EasydictApp.swift uses the menu glyph as a template. Windows draws the
    // taskbar using the Windows theme, independently of the app's own appearance.
    private void UpdateTrayIcon()
    {
        if (_tray == null) return;
        var dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "SystemUsesLightTheme", 0) is 0;
        var name = dark ? "TrayWhite" : "TrayBlack";
        if (name == _trayResource) return;
        var previous = _tray.Icon;
        using var stream = GetResourceStream(
            new Uri($"pack://application:,,,/Easydict;component/Resources/{name}.ico")).Stream;
        var size = Forms.SystemInformation.SmallIconSize;
        _tray.Icon = new System.Drawing.Icon(stream, size);
        _trayResource = name;
        previous?.Dispose();
    }

    private void SetSelection(bool enabled)
    {
        if (!enabled) { _selection?.Dispose(); _selection = null; }
        else if (_selection == null)
        {
            _selection = new SelectionMonitor(text =>
            {
                if (_capture.Selecting || !PrepareLookup()) return;
                _capture.Cancel();
                _panel.Open(text, autoQuery: _settings.AutoQuerySelectedText);
            }, () => _settings) { CanInspect = () => _dialog?.IsSheetOpen != true && !_capture.Selecting && !_panel.Exiting };
            _selection.ExternalPressed += _panel.DismissPassive;
        }
    }

    private void Notify(string text) => _tray?.ShowBalloonTip(3000, "Easydict", text, Forms.ToolTipIcon.Warning);

    private void Read(string text)
    {
        try { _speech.Read(text); }
        catch { Notify("无法朗读，请检查系统语音包"); }
    }

    private void PreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            UpdateTrayIcon();
            Theme.Apply(_settings.Theme);
        });
    }

    private void OpenInput()
    {
        CancelSelection();
        if (_capture.Selecting) return;
        _capture.Cancel();
        _menu?.Close();
        if (_dialog != null) _dialog.Activate();
        else if (_settingsDamaged) OpenSettings();
        else if (_panel.IsVisible && _panel.IsActive)
        {
            _panel.Surface.Editor.Focus();
            _panel.Surface.Editor.SelectAll();
        }
        else _panel.Open();
    }

    private void ExitApplication()
    {
        _selectionRevision++;
        _panel.Exiting = true;
        _capture.Cancel();
        Shutdown();
    }

    private void OpenSettings() => OpenSettings(checkUpdates: false);

    // QueryWindowManager.present closes settings when a new lookup takes over.
    // Leave the source app focused during a passive lookup or shortcut selection.
    private bool PrepareLookup()
    {
        if (_dialog == null) return true;
        var foreground = MouseInput.Foreground;
        if (_settingsDamaged || !_dialog.TryCloseForLookup()) return false;
        _dialog = null;
        return foreground == MouseInput.Foreground;
    }

    private void OpenSettings(bool checkUpdates)
    {
        CancelSelection();
        if (_dialog != null) { _dialog.Activate(); return; }
        _capture.Cancel();
        _panel.DialogOpen = true;
        try
        {
            var dialog = _dialog = new SettingsWindow(_settings, SaveSettings, _updates);
            if (checkUpdates) dialog.Loaded += (_, _) => dialog.CheckUpdates();
            if (_panel.IsVisible) dialog.Owner = _panel;
            dialog.ShowDialog();
            if (dialog.RestartRequested) ExitApplication();
        }
        finally
        {
            bool restoreEditor = _dialog != null;
            _panel.DialogOpen = false;
            _dialog = null;
            if (restoreEditor && !_panel.Exiting && _panel.IsVisible) { _panel.Activate(); _panel.Surface.Editor.Focus(); }
        }
    }

    private void SaveSettings(Settings next)
    {
        if (next == _settings) return;
        bool shortcutsChanged = next.Hotkey != _settings.Hotkey || next.SelectHotkey != _settings.SelectHotkey ||
                       next.PasteboardHotkey != _settings.PasteboardHotkey ||
                       next.ScreenshotHotkey != _settings.ScreenshotHotkey || next.OcrHotkey != _settings.OcrHotkey;
        bool selectionChanged = next.SelectionEnabled != _settings.SelectionEnabled;
        bool startupChanged = next.StartAtLogin != _settings.StartAtLogin;
        if (shortcutsChanged) _hotkeys.Register(next, previous: _settings);
        try
        {
            if (selectionChanged) SetSelection(next.SelectionEnabled);
            if (startupChanged) next.ApplyStartup();
            next.Save();
        }
        catch
        {
            if (shortcutsChanged) _hotkeys.Register(_settings, Notify);
            if (selectionChanged)
                try { SetSelection(_settings.SelectionEnabled); } catch (Win32Exception) { }
            if (startupChanged)
                try { _settings.ApplyStartup(); } catch { }
            throw new InvalidOperationException(startupChanged ? "无法更改开机自启动，请检查系统权限" :
                selectionChanged ? "无法更改划词设置，请重试" : "无法保存设置，请重试");
        }
        if (_settings.ApiKey != next.ApiKey || _settings.Model != next.Model ||
            _settings.YoudaoEnabled != next.YoudaoEnabled || _settings.BingEnabled != next.BingEnabled ||
            _settings.GoogleEnabled != next.GoogleEnabled || _settings.DeepSeekEnabled != next.DeepSeekEnabled ||
            _settings.ServiceOrder != next.ServiceOrder ||
            _settings.ReplaceNewlineWithSpace != next.ReplaceNewlineWithSpace ||
            _settings.RemoveCodeComments != next.RemoveCodeComments ||
            _settings.AutoSplitWords != next.AutoSplitWords) _panel.ResetResults();
        if (_settings.SelectionEnabled && !next.SelectionEnabled) _panel.DismissPassive();
        if (_settings.AutoCopyFirst && !next.AutoCopyFirst) _panel.DisableAutoCopy();
        var previous = _settings;
        _settings = next;
        if (_settingsDamaged || previous.AutoCheckUpdates != next.AutoCheckUpdates)
            _updates.SetAutomatic(next.AutoCheckUpdates);
        _settingsDamaged = false;
        if (previous.Theme != next.Theme) Theme.Apply(next.Theme);
        if (previous.FontSizeIndex != next.FontSizeIndex)
        {
            Theme.SetFontSize(next.FontSizeIndex);
            _panel.FitHeight(false);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= PreferenceChanged;
        _updates.Dispose();
        _selection?.Dispose();
        _capture?.Cancel();
        _hotkeys?.Dispose();
        _speech.Dispose();
        _tray?.Icon?.Dispose();
        _tray?.Dispose();
        _activation?.Unregister(null);
        _instance?.Dispose();
        base.OnExit(e);
    }
}
