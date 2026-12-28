using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Easydict.Translation;
using Easydict.UI;
using Easydict.Updates;
using Screen = System.Windows.Forms.Screen;

namespace Easydict.Preferences;

// SettingsView.swift: preserve the tab order, split service list/detail and modal sheets.
public partial class SettingsWindow : Window
{
    private const string EyeOpenData =
        "M1 8 Q8 2 15 8 Q8 14 1 8 Z M10.2 8 A2.2 2.2 0 1 1 5.8 8 A2.2 2.2 0 1 1 10.2 8 Z";
    private const string EyeClosedData =
        "M1 8 Q8 2 15 8 Q8 14 1 8 Z M2 14 L14 2";

    private sealed record ServiceMeta(string Id, string Title, string Icon, bool RequiresKey);

    private static readonly Dictionary<string, ServiceMeta> Services = new(StringComparer.Ordinal)
    {
        [Settings.YoudaoServiceId] = new(Settings.YoudaoServiceId, "有道词典", "Youdao", false),
        [Settings.BingServiceId] = new(Settings.BingServiceId, "Bing 翻译", "Bing", false),
        [Settings.GoogleServiceId] = new(Settings.GoogleServiceId, "Google 翻译", "Google", false),
        [Settings.DeepSeekServiceId] = new(Settings.DeepSeekServiceId, "DeepSeek", "DeepSeek", true)
    };

    private sealed record ServiceRowElements(string Id, Border Row);

    // Last successful write. An unfinished text edit must never ride along with another setting.
    private Settings _current;
    private readonly Action<Settings> _save;
    private readonly AppUpdater _updates;
    private List<string> _serviceOrder;
    private readonly Dictionary<string, CheckBox> _serviceToggles;
    private readonly List<ServiceRowElements> _serviceRows = [];
    private string _selectedServiceId;
    private string? _dragServiceId;
    private Point _dragStart;
    private bool _draggingService;
    private int _dropSlot = -1;
    private bool _syncingSecret;
    private bool _syncingModels;
    private bool _keyEdited;
    private bool _modelsEdited;
    private bool _restoringCopy;
    private bool _secretShown;
    private CancellationTokenSource? _validation;
    private CancellationTokenSource? _modelFetch;
    private Func<CancellationToken, Task<string[]>>? _remoteModelFetcher;
    private string[] _remoteModels = [];
    private readonly HashSet<string> _selectedRemoteModels = new(StringComparer.OrdinalIgnoreCase);
    private bool _validating;
    private bool _remoteModelsSheetActive;

    internal readonly CheckBox Youdao;
    internal readonly CheckBox Bing;
    internal readonly CheckBox Google;
    internal readonly CheckBox DeepSeek;
    internal bool RestartRequested { get; private set; }
    internal bool IsSheetOpen => SheetOverlay.Visibility == Visibility.Visible;

    internal SettingsWindow(Settings current, Action<Settings> save, AppUpdater updates)
    {
        InitializeComponent();
        _current = current;
        _save = save;
        _updates = updates;
        _serviceOrder = [.. current.GetServiceOrder()];
        _selectedServiceId = _serviceOrder[0];

        Youdao = CreateServiceSwitch(Services[Settings.YoudaoServiceId]);
        Bing = CreateServiceSwitch(Services[Settings.BingServiceId]);
        Google = CreateServiceSwitch(Services[Settings.GoogleServiceId]);
        DeepSeek = CreateServiceSwitch(Services[Settings.DeepSeekServiceId]);
        _serviceToggles = new(StringComparer.Ordinal)
        {
            [Settings.YoudaoServiceId] = Youdao,
            [Settings.BingServiceId] = Bing,
            [Settings.GoogleServiceId] = Google,
            [Settings.DeepSeekServiceId] = DeepSeek
        };
        RenderServiceList();
        UpdateServiceDetail();

        BindSwitch(Youdao, current.YoudaoEnabled, ServiceError, v => _current with { YoudaoEnabled = v });
        BindSwitch(Bing, current.BingEnabled, ServiceError, v => _current with { BingEnabled = v });
        BindSwitch(Google, current.GoogleEnabled, ServiceError, v => _current with { GoogleEnabled = v });
        BindSwitch(DeepSeek, current.DeepSeekEnabled, ServiceError, v => _current with { DeepSeekEnabled = v });

        BindSwitch(AutoUpdates, current.AutoCheckUpdates, SheetError, v => _current with { AutoCheckUpdates = v });
        LocalVersion.Text = $"当前版本 {_updates.VersionText}";
        _updates.Changed += ShowUpdateState;
        Deactivated += (_, _) =>
        {
            HideSecret();
            CommitServiceEdits();
        };
        Closed += (_, _) =>
        {
            _updates.Changed -= ShowUpdateState;
            CancelValidation();
            CancelModelFetch();
        };
        ShowUpdateState();

        BindShortcut(Hotkey, current.Hotkey, ShortcutError, v => _current with { Hotkey = v });
        BindShortcut(SelectKey, current.SelectHotkey, ShortcutError, v => _current with { SelectHotkey = v });
        BindShortcut(PasteboardKey, current.PasteboardHotkey, ShortcutError, v => _current with { PasteboardHotkey = v });
        BindShortcut(ScreenshotKey, current.ScreenshotHotkey, ScreenshotError, v => _current with { ScreenshotHotkey = v });
        BindShortcut(OcrKey, current.OcrHotkey, ScreenshotError, v => _current with { OcrHotkey = v });

        BindSwitch(QueryOcr, current.AutoQueryOcrText, OcrError, v => _current with { AutoQueryOcrText = v });
        BindSwitch(CopyOcr, current.AutoCopyOcrText, OcrError, v => _current with { AutoCopyOcrText = v });
        BindSwitch(Selection, current.SelectionEnabled, SelectionError, v => _current with { SelectionEnabled = v });
        BindSwitch(AutoQuerySelection, current.AutoQuerySelectedText, SelectionError, v => _current with { AutoQuerySelectedText = v });
        BindSwitch(ClickToQuery, current.ClickQuery, SelectionError, v => _current with { ClickQuery = v });
        RestoreCopySettings();
        CopyApps.TextChanged += (_, _) => CopyError.Visibility = Visibility.Collapsed;
        CopyApps.LostKeyboardFocus += (_, e) =>
        {
            if (e.NewFocus != SheetDone || Mouse.LeftButton != MouseButtonState.Pressed) CommitCopySettings();
        };
        CopyMode.SelectionChanged += CopyModeChanged;

        Scale.Value = current.FontSizeIndex;
        Scale.SizeChanged += (_, _) => UpdateScaleStops();
        Scale.ValueChanged += (_, e) =>
        {
            UpdateScaleStops();
            if (!Commit(_current with { FontSizeIndex = (int)e.NewValue }, GeneralError))
                Scale.Value = e.OldValue;
        };
        Minimum.Value = current.MinSelectionLength;
        Minimum.ValueChanged += (_, e) =>
        {
            if (!Commit(_current with { MinSelectionLength = (int)e.NewValue }, SheetError))
                Minimum.Value = e.OldValue;
        };
        BindSwitch(NoEnglish, current.ExcludeEnglish, SheetError, v => _current with { ExcludeEnglish = v });
        BindSwitch(NoChinese, current.ExcludeChinese, SheetError, v => _current with { ExcludeChinese = v });
        BindSwitch(AutoPaste, current.AutoQueryPastedText, SheetError, v => _current with { AutoQueryPastedText = v });
        BindSwitch(AutoCopy, current.AutoCopyFirst, SheetError, v => _current with { AutoCopyFirst = v });
        BindSwitch(ReplaceNewline, current.ReplaceNewlineWithSpace, SheetError, v => _current with { ReplaceNewlineWithSpace = v });
        BindSwitch(RemoveComments, current.RemoveCodeComments, SheetError, v => _current with { RemoveCodeComments = v });
        BindSwitch(SplitWords, current.AutoSplitWords, SheetError, v => _current with { AutoSplitWords = v });

        AtCursor.IsChecked = current.FollowMouse;
        AtRight.IsChecked = !current.FollowMouse;
        AtRight.Checked += PositionChanged;
        AtCursor.Checked += PositionChanged;
        UpdateWindowPositionSummary();

        SystemTheme.IsChecked = current.Theme == "System";
        Dark.IsChecked = current.Theme == "Dark";
        Light.IsChecked = current.Theme == "Light";
        SystemTheme.Checked += AppearanceChanged;
        Light.Checked += AppearanceChanged;
        Dark.Checked += AppearanceChanged;
        BindSwitch(Startup, current.StartAtLogin, GeneralError, v => _current with { StartAtLogin = v });

        Secret.Password = current.ApiKey;
        SupportedModels.Text = current.SupportedModels;
        SyncModelChoices(current.Model);
        _keyEdited = _modelsEdited = false;
        Secret.LostKeyboardFocus += ServiceFieldLostFocus;
        SecretVisible.LostKeyboardFocus += ServiceFieldLostFocus;
        SupportedModels.LostKeyboardFocus += ServiceFieldLostFocus;
        UpdateValidationButton();

        Tabs.SelectedValue = current.HasEnabledService ? current.SelectedTab : "service";
        if (Tabs.SelectedIndex < 0) Tabs.SelectedIndex = 0;
        Tabs.SelectionChanged += PageChanged;
    }

    private CheckBox CreateServiceSwitch(ServiceMeta meta)
    {
        var toggle = new CheckBox
        {
            Style = (Style)FindResource("MiniSwitch"),
            Margin = new Thickness(8, 0, 2, 0)
        };
        AutomationProperties.SetName(toggle, meta.Title);
        return toggle;
    }

    internal void SelectService(string id)
    {
        if (!Services.ContainsKey(id)) return;
        if (_selectedServiceId != id && !CommitServiceEdits()) return;
        if (id != Settings.DeepSeekServiceId) HideSecret();
        _selectedServiceId = id;
        UpdateServiceSelectionVisuals();
        UpdateServiceDetail();
    }

    internal void MoveService(string id, int delta)
    {
        int index = _serviceOrder.IndexOf(id);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= _serviceOrder.Count) return;
        ReorderService(id, target);
    }

    internal void ReorderService(string id, int targetIndex)
    {
        int current = _serviceOrder.IndexOf(id);
        if (current < 0) return;
        int clamped = Math.Clamp(targetIndex, 0, _serviceOrder.Count - 1);
        if (current == clamped) return;
        var order = new List<string>(_serviceOrder);
        order.RemoveAt(current);
        order.Insert(clamped, id);
        if (!Commit(_current with { ServiceOrder = string.Join(',', order) }, ServiceError)) return;
        _serviceOrder = order;
        RenderServiceList();
    }

    private void RenderServiceList()
    {
        foreach (var toggle in _serviceToggles.Values)
            if (toggle.Parent is Panel parent) parent.Children.Remove(toggle);
        ServiceList.Children.Clear();
        _serviceRows.Clear();

        foreach (string id in _serviceOrder)
        {
            var meta = Services[id];
            var toggle = _serviceToggles[id];

            var row = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 0, 6, 0),
                Height = 40,
                Margin = new Thickness(0, 1, 0, 1),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Tag = id
            };

            var dock = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(toggle, Dock.Right);
            dock.Children.Add(toggle);

            var badge = CreateRequirementBadge(meta.RequiresKey);
            DockPanel.SetDock(badge, Dock.Right);
            dock.Children.Add(badge);

            var label = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var image = new Image
            {
                Source = new BitmapImage(new Uri($"pack://application:,,,/Easydict;component/Resources/{meta.Icon}.png")),
                Width = 18,
                Height = 18,
                Margin = new Thickness(0, 0, 8, 0)
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var title = new TextBlock
            {
                Text = meta.Title,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            label.Children.Add(image);
            label.Children.Add(title);
            dock.Children.Add(label);

            row.Child = dock;
            row.PreviewMouseLeftButtonDown += (s, e) => ServiceRowMouseDown(id, toggle, e);
            _serviceRows.Add(new(id, row));
            ServiceList.Children.Add(row);
        }

        UpdateServiceSelectionVisuals();
    }

    private static Border CreateRequirementBadge(bool requiresKey)
    {
        var text = new TextBlock
        {
            Text = requiresKey ? "key" : "no-key",
            FontSize = 10.5,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, requiresKey ? "BadgeKeyText" : "Faint");

        var badge = new Border
        {
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 1.5, 6, 1.5),
            BorderThickness = new Thickness(0.75),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 2, 0),
            Child = text
        };
        badge.SetResourceReference(Border.BackgroundProperty, requiresKey ? "BadgeKeyFill" : "BadgeNoneFill");
        badge.SetResourceReference(Border.BorderBrushProperty, requiresKey ? "BadgeKeyBorder" : "BadgeNoneBorder");
        return badge;
    }

    private void UpdateServiceSelectionVisuals()
    {
        foreach (var item in _serviceRows)
        {
            if (item.Id == _selectedServiceId)
                item.Row.SetResourceReference(Border.BackgroundProperty, "AccentTint");
            else
                item.Row.Background = Brushes.Transparent;
        }
    }

    private void UpdateServiceDetail()
    {
        bool deepSeek = _selectedServiceId == Settings.DeepSeekServiceId;
        DeepSeekDetail.Visibility = deepSeek ? Visibility.Visible : Visibility.Collapsed;
        NoConfigNotice.Visibility = deepSeek ? Visibility.Collapsed : Visibility.Visible;
        if (!deepSeek && Services.TryGetValue(_selectedServiceId, out var meta))
            NoConfigNotice.Text = $"{meta.Title}没有可供配置的选项";
    }

    private void ServiceRowMouseDown(string id, CheckBox toggle, MouseButtonEventArgs e)
    {
        if (IsDescendantOf(e.OriginalSource as DependencyObject, toggle)) return;
        SelectService(id);
        _dragServiceId = id;
        _dragStart = e.GetPosition(ServiceList);
        _draggingService = false;
        _dropSlot = -1;
    }

    private void ServiceListMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragServiceId == null || e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(ServiceList);
        if (!_draggingService)
        {
            if (Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _draggingService = true;
            ServiceList.CaptureMouse();
            foreach (var item in _serviceRows)
                if (item.Id == _dragServiceId) item.Row.Opacity = 0.45;
        }

        UpdateDropIndicator(pos.Y);
    }

    private void UpdateDropIndicator(double y)
    {
        int slot = _serviceRows.Count;
        double lineY = 0;
        for (int i = 0; i < _serviceRows.Count; i++)
        {
            var row = _serviceRows[i].Row;
            var top = row.TranslatePoint(new Point(0, 0), ServiceDragOverlay).Y;
            var mid = top + row.ActualHeight / 2;
            if (y + ServiceList.Margin.Top < mid)
            {
                slot = i;
                lineY = Math.Max(4, top - 1);
                break;
            }
            lineY = top + row.ActualHeight + 1;
        }

        _dropSlot = slot;
        ServiceDropLine.Width = Math.Max(0, ServiceList.ActualWidth - 8);
        Canvas.SetLeft(ServiceDropLine, ServiceList.Margin.Left + 4);
        Canvas.SetTop(ServiceDropLine, lineY);
        ServiceDropLine.Visibility = Visibility.Visible;
    }

    private void ServiceListMouseUp(object sender, MouseButtonEventArgs e) => FinishServiceDrag(commit: true);

    private void ServiceListLostCapture(object sender, MouseEventArgs e) => FinishServiceDrag(commit: false);

    private void FinishServiceDrag(bool commit)
    {
        var dragged = _dragServiceId;
        bool wasDragging = _draggingService;
        int slot = _dropSlot;
        _dragServiceId = null;
        _draggingService = false;
        _dropSlot = -1;
        ServiceDropLine.Visibility = Visibility.Collapsed;
        foreach (var item in _serviceRows) item.Row.Opacity = 1;
        if (ServiceList.IsMouseCaptured) ServiceList.ReleaseMouseCapture();

        if (!commit || !wasDragging || dragged == null || slot < 0) return;
        int current = _serviceOrder.IndexOf(dragged);
        if (current < 0) return;
        int target = slot > current ? slot - 1 : slot;
        ReorderService(dragged, target);
    }

    private static bool IsDescendantOf(DependencyObject? node, DependencyObject ancestor)
    {
        while (node != null)
        {
            if (node == ancestor) return true;
            node = VisualTreeHelper.GetParent(node);
        }
        return false;
    }

    // ModalSheetContainer helpers
    internal void OpenUpdatesSheet() => OpenSheet("检查更新", UpdatesSheetBody);
    internal void OpenWindowDisplaySheet() => OpenSheet("查询窗口与显示", WindowDisplaySheetBody);
    internal void OpenBehaviorSheet() => OpenSheet("查询行为与文本处理", BehaviorSheetBody);
    internal void OpenIconConditionsSheet() => OpenSheet("图标触发条件", IconConditionsSheetBody);

    internal void OpenRemoteModelsSheet(Func<CancellationToken, Task<string[]>>? fetcher = null)
    {
        _remoteModelFetcher = fetcher ?? (token => Translator.FetchDeepSeekModelsAsync(CurrentApiKey, token));
        _remoteModelsSheetActive = true;
        OpenSheet("获取模型列表", RemoteModelsSheetBody, confirmable: true);
        RemoteModelsSearch.Text = "";
        RemoteModelsSearchPlaceholder.Visibility = Visibility.Visible;
        _ = LoadRemoteModelsAsync();
    }

    private void OpenSheet(string title, UIElement body, bool confirmable = false)
    {
        SheetError.Text = "";
        UpdatesSheetBody.Visibility = Visibility.Collapsed;
        WindowDisplaySheetBody.Visibility = Visibility.Collapsed;
        BehaviorSheetBody.Visibility = Visibility.Collapsed;
        IconConditionsSheetBody.Visibility = Visibility.Collapsed;
        CopySheetBody.Visibility = Visibility.Collapsed;
        RemoteModelsSheetBody.Visibility = Visibility.Collapsed;
        if (!confirmable) _remoteModelsSheetActive = false;
        SheetCancel.Visibility = confirmable ? Visibility.Visible : Visibility.Collapsed;
        SheetDone.Content = confirmable ? "确定" : "完成";
        SheetDone.IsEnabled = !confirmable;
        SheetTitle.Text = title;
        body.Visibility = Visibility.Visible;
        MainSettings.IsEnabled = false;
        SheetOverlay.Visibility = Visibility.Visible;
        (confirmable ? SheetCancel : SheetDone).Focus();
    }

    internal void CloseSheet()
    {
        if (CopySheetBody.Visibility == Visibility.Visible)
            RestoreCopySettings();
        CancelModelFetch();
        _remoteModelsSheetActive = false;
        SheetCancel.Visibility = Visibility.Collapsed;
        SheetDone.Content = "完成";
        SheetDone.IsEnabled = true;
        SheetOverlay.Visibility = Visibility.Collapsed;
        MainSettings.IsEnabled = true;
        UpdateWindowPositionSummary();
    }

    private void OpenUpdatesSheetClick(object sender, RoutedEventArgs e) => OpenUpdatesSheet();
    private void OpenWindowSheetClick(object sender, RoutedEventArgs e) => OpenWindowDisplaySheet();
    private void OpenBehaviorSheetClick(object sender, RoutedEventArgs e) => OpenBehaviorSheet();
    private void OpenConditionsSheetClick(object sender, RoutedEventArgs e) => OpenIconConditionsSheet();
    private void OpenCopySheetClick(object sender, RoutedEventArgs e) => OpenCopySheet();
    private void OpenCopySheet() => OpenSheet("强制取词", CopySheetBody);

    private void ChooseCopyApps(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Title = "添加应用", Filter = "应用程序 (*.exe)|*.exe", Multiselect = true, AddToRecent = false
        };
        if (picker.ShowDialog(this) == true)
        {
            CopyApps.Text = string.Join(", ", Settings.ApplicationNames(CopyApps.Text)
                .Concat(picker.SafeFileNames).Distinct(StringComparer.OrdinalIgnoreCase));
            CommitCopySettings();
        }
    }
    private void OpenRemoteModelsClick(object sender, RoutedEventArgs e)
    {
        if (!CommitServiceEdits() || CurrentApiKey.Length == 0) return;
        OpenRemoteModelsSheet();
    }

    private void CancelSheetClick(object sender, RoutedEventArgs e) => CloseSheet();

    private void CloseSheetClick(object sender, RoutedEventArgs e)
    {
        if (CopySheetBody.Visibility == Visibility.Visible && !CommitCopySettings())
        {
            CopyApps.Focus();
            return;
        }
        if (_remoteModelsSheetActive && _remoteModels.Length > 0)
        {
            var existing = Settings.ParseSupportedModels(SupportedModels.Text);
            var merged = MergeRemoteModels(existing, _remoteModels, _selectedRemoteModels);
            if (!SaveModels(string.Join(", ", merged), _current.Model, SheetError)) return;
        }
        CloseSheet();
    }

    // Matches upstream ModelSettings.updateModels: keeps manual entries outside the remote catalog,
    // drops unchecked remote entries, and appends newly selected remote entries.
    internal static string[] MergeRemoteModels(string[] existing, string[] remote, ISet<string> selected)
    {
        var remoteSet = new HashSet<string>(remote, StringComparer.OrdinalIgnoreCase);
        var selectedSet = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var id in existing)
            if ((!remoteSet.Contains(id) || selectedSet.Contains(id)) && seen.Add(id))
                result.Add(id);
        foreach (var id in remote)
            if (selectedSet.Contains(id) && seen.Add(id))
                result.Add(id);
        return [.. result];
    }

    private async Task LoadRemoteModelsAsync()
    {
        CancelModelFetch();
        if (_remoteModelFetcher == null) return;
        var cts = new CancellationTokenSource();
        _modelFetch = cts;
        _remoteModels = [];
        _selectedRemoteModels.Clear();
        RemoteModelsLoading.Visibility = Visibility.Visible;
        RemoteModelsError.Visibility = Visibility.Collapsed;
        RemoteModelsPicker.Visibility = Visibility.Collapsed;
        SheetDone.IsEnabled = false;
        try
        {
            var fetched = await _remoteModelFetcher(cts.Token);
            if (_modelFetch != cts || !_remoteModelsSheetActive) return;
            _remoteModels = fetched;
            var existing = new HashSet<string>(Settings.ParseSupportedModels(SupportedModels.Text),
                StringComparer.OrdinalIgnoreCase);
            foreach (var id in fetched)
                if (existing.Contains(id)) _selectedRemoteModels.Add(id);
            RemoteModelsLoading.Visibility = Visibility.Collapsed;
            RemoteModelsPicker.Visibility = Visibility.Visible;
            RenderRemoteModels();
            SheetDone.IsEnabled = _remoteModels.Length > 0;
            if (IsActive)
            {
                RemoteModelsPicker.UpdateLayout();
                RemoteModelsSearch.Focus();
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error)
        {
            if (_modelFetch != cts || !_remoteModelsSheetActive) return;
            RemoteModelsLoading.Visibility = Visibility.Collapsed;
            RemoteModelsErrorText.Text = error is InvalidOperationException ? error.Message : "无法获取模型列表，请重试";
            RemoteModelsError.Visibility = Visibility.Visible;
            SheetDone.IsEnabled = false;
        }
    }

    private void RenderRemoteModels()
    {
        RemoteModelsList.Children.Clear();
        var filtered = FilteredRemoteModels();
        for (int i = 0; i < filtered.Length; i++)
        {
            if (i > 0) RemoteModelsList.Children.Add(new Separator());
            string id = filtered[i];
            var toggle = new CheckBox
            {
                Content = id,
                IsChecked = _selectedRemoteModels.Contains(id),
                MinHeight = 34
            };
            toggle.Checked += (_, _) => { _selectedRemoteModels.Add(id); UpdateSelectAllModelsLabel(); };
            toggle.Unchecked += (_, _) => { _selectedRemoteModels.Remove(id); UpdateSelectAllModelsLabel(); };
            RemoteModelsList.Children.Add(toggle);
        }
        UpdateSelectAllModelsLabel();
    }

    private string[] FilteredRemoteModels()
    {
        var query = RemoteModelsSearch.Text.Trim();
        if (query.Length == 0) return _remoteModels;
        return [.. _remoteModels.Where(id => id.Contains(query, StringComparison.OrdinalIgnoreCase))];
    }

    private void UpdateSelectAllModelsLabel()
    {
        var filtered = FilteredRemoteModels();
        RemoteModelsSelectAll.IsEnabled = filtered.Length > 0;
        bool all = filtered.Length > 0 && filtered.All(_selectedRemoteModels.Contains);
        RemoteModelsSelectAll.Content = all ? "取消全选" : "全选";
    }

    private void RemoteModelsSearchChanged(object sender, TextChangedEventArgs e)
    {
        RemoteModelsSearchPlaceholder.Visibility = RemoteModelsSearch.Text.Length == 0
            ? Visibility.Visible : Visibility.Collapsed;
        RenderRemoteModels();
    }

    private void ToggleSelectAllModelsClick(object sender, RoutedEventArgs e)
    {
        var filtered = FilteredRemoteModels();
        if (filtered.Length == 0) return;
        bool all = filtered.All(_selectedRemoteModels.Contains);
        foreach (var id in filtered)
        {
            if (all) _selectedRemoteModels.Remove(id);
            else _selectedRemoteModels.Add(id);
        }
        RenderRemoteModels();
    }

    private void RetryFetchModelsClick(object sender, RoutedEventArgs e) => _ = LoadRemoteModelsAsync();

    private void CancelModelFetch()
    {
        _modelFetch?.Cancel();
        _modelFetch?.Dispose();
        _modelFetch = null;
    }

    private void WindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Model.IsDropDownOpen || CopyMode.IsDropDownOpen) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (!IsSheetOpen) Close();
            else
            {
                // Escape discards an incomplete application name, never an applied preference.
                if (CopySheetBody.Visibility == Visibility.Visible) CommitCopySettings();
                CloseSheet();
            }
            return;
        }
        if (IsSheetOpen) return;
        if (e.Key == Key.Enter && (Secret.IsKeyboardFocused || SecretVisible.IsKeyboardFocused || SupportedModels.IsKeyboardFocused))
        {
            e.Handled = true;
            CommitServiceEdits();
            return;
        }
        if (Tabs.SelectedValue is "service" && Keyboard.Modifiers == ModifierKeys.Alt)
        {
            if (e.SystemKey == Key.Up) { MoveService(_selectedServiceId, -1); e.Handled = true; }
            else if (e.SystemKey == Key.Down) { MoveService(_selectedServiceId, 1); e.Handled = true; }
        }
    }

    private void UpdateWindowPositionSummary() =>
        WindowPositionSummary.Text = AtCursor.IsChecked == true ? "鼠标位置" : "屏幕右侧";

    internal void CheckUpdates()
    {
        Tabs.SelectedValue = "general";
        OpenUpdatesSheet();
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
        GeneralVersionBadge.Text = version != null && state is UpdateState.Available or UpdateState.Ready
            ? $"发现新版本 v{version}"
            : $"v{_updates.VersionText}";
        UpdateAction.IsEnabled = state != UpdateState.Checking;
        UpdateAction.ToolTip = state == UpdateState.Ready ? "安装更新并重启 Easydict" : null;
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
        catch { SheetError.Text = "无法打开 GitHub 发布页"; }
    }

    private void RunUpdateAction(object sender, RoutedEventArgs e)
    {
        SheetError.Text = "";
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
                if (!CommitServiceEdits()) return;
                try { _updates.InstallOnExit(); }
                catch { SheetError.Text = "无法启动更新程序，请从发布页下载"; return; }
                RestartRequested = true;
                Close();
                break;
            default:
                CheckUpdates();
                break;
        }
    }

    private void ToggleSecretVisibility(object sender, RoutedEventArgs e)
    {
        if (!_secretShown) { ShowSecret(); return; }
        HideSecret();
        Secret.Focus();
    }

    private void ShowSecret()
    {
        _secretShown = true;
        _syncingSecret = true;
        SecretVisible.Text = Secret.Password;
        _syncingSecret = false;
        Secret.Visibility = Visibility.Collapsed;
        SecretVisible.Visibility = Visibility.Visible;
        EyeGlyph.Data = Geometry.Parse(EyeClosedData);
        SecretVisible.Focus();
        SecretVisible.CaretIndex = SecretVisible.Text.Length;
    }

    private void HideSecret()
    {
        if (!_secretShown) return;
        _secretShown = false;
        _syncingSecret = true;
        Secret.Password = SecretVisible.Text;
        SecretVisible.Text = "";
        _syncingSecret = false;
        SecretVisible.Visibility = Visibility.Collapsed;
        Secret.Visibility = Visibility.Visible;
        EyeGlyph.Data = Geometry.Parse(EyeOpenData);
    }

    private string CurrentApiKey => (_secretShown ? SecretVisible.Text : Secret.Password).Trim();

    private string CurrentModel => Model.SelectedItem as string ?? "";

    private async void RunValidateDeepSeek(object sender, RoutedEventArgs e)
    {
        if (!CommitServiceEdits()) return;
        string apiKey = CurrentApiKey;
        if (apiKey.Length == 0 || CurrentModel.Length == 0 || _validating) return;
        string model = CurrentModel;

        CancelValidation();
        var cts = new CancellationTokenSource();
        _validation = cts;
        _validating = true;
        ValidateDeepSeek.Content = "验证中…";
        ValidateStatus.Text = "";
        UpdateValidationButton();
        try
        {
            await Translator.ValidateDeepSeekAsync(apiKey, model, cts.Token);
            if (_validation != cts) return;
            ValidateStatus.SetResourceReference(TextBlock.ForegroundProperty, "SuccessText");
            ValidateStatus.Text = "验证成功";
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error)
        {
            if (_validation != cts) return;
            ValidateStatus.SetResourceReference(TextBlock.ForegroundProperty, "ErrorText");
            ValidateStatus.Text = error is InvalidOperationException ? error.Message : "验证失败，请重试";
        }
        finally
        {
            if (_validation == cts)
            {
                _validating = false;
                ValidateDeepSeek.Content = "验证";
                UpdateValidationButton();
            }
        }
    }

    private void CancelValidation()
    {
        _validation?.Cancel();
        _validation?.Dispose();
        _validation = null;
        if (_validating)
        {
            _validating = false;
            ValidateDeepSeek.Content = "验证";
        }
    }

    private void UpdateValidationButton()
    {
        bool hasKey = _secretShown ? SecretVisible.Text.Length > 0 : Secret.SecurePassword.Length > 0;
        Placeholder.Visibility = hasKey ? Visibility.Collapsed : Visibility.Visible;
        ValidateDeepSeek.IsEnabled = !_validating && hasKey && CurrentModel.Length > 0;
        FetchModelsButton.IsEnabled = hasKey;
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

    private void AppearanceChanged(object sender, RoutedEventArgs e)
    {
        string theme = sender == Dark ? "Dark" : sender == Light ? "Light" : "System";
        if (!Commit(_current with { Theme = theme }, GeneralError))
            (_current.Theme == "Dark" ? Dark : _current.Theme == "Light" ? Light : SystemTheme).IsChecked = true;
    }

    private void PositionChanged(object sender, RoutedEventArgs e)
    {
        if (!Commit(_current with { FollowMouse = sender == AtCursor }, SheetError))
            (_current.FollowMouse ? AtCursor : AtRight).IsChecked = true;
        UpdateWindowPositionSummary();
    }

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
        if (e.OriginalSource != Tabs || Tabs.SelectedValue is not string tab) return;
        if (tab != "service")
        {
            if (!CommitServiceEdits()) { Tabs.SelectedValue = "service"; return; }
            HideSecret();
        }
        if (Tabs.Template?.FindName("Pages", Tabs) is ScrollViewer pages) pages.ScrollToTop();
        if (_current.HasEnabledService)
            Commit(_current with { SelectedTab = tab }, tab switch
            {
                "service" => ServiceError,
                "translation" => ShortcutError,
                "selection" => SelectionError,
                "screenshot" => ScreenshotError,
                _ => GeneralError
            });
    }

    // Registered keys arrive as WM_HOTKEY, not as a TextBox KeyDown.
    internal void RecordRegisteredShortcut(string shortcut)
    {
        if (Keyboard.FocusedElement is TextBox box &&
            (box == Hotkey || box == SelectKey || box == PasteboardKey || box == ScreenshotKey || box == OcrKey))
        {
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
        var error = box == ScreenshotKey || box == OcrKey ? ScreenshotError : ShortcutError;
        error.Text = "";
        if (key is Key.Back or Key.Delete)
        {
            box.Clear();
            return;
        }
        var mods = Keyboard.Modifiers;
        bool function = key is >= Key.F1 and <= Key.F24;
        bool letterOrDigit = key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9;
        if (mods.HasFlag(ModifierKeys.Windows) ||
            (!function && (!letterOrDigit || (mods & (ModifierKeys.Control | ModifierKeys.Alt)) == 0)))
        {
            error.Text = "请按下 Ctrl 或 Alt 与字母、数字的组合，或使用功能键";
            return;
        }

        box.Text = (mods.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") +
                      (mods.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") +
                      (mods.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") +
                      (key is >= Key.D0 and <= Key.D9 ? (key - Key.D0).ToString() : key.ToString());
    }

    private void KeyChanged(object sender, RoutedEventArgs e)
    {
        if (_syncingSecret) return;
        _keyEdited = true;
        CancelValidation();
        ValidateStatus.Text = "";
        UpdateValidationButton();
    }

    private void SyncModelChoices(string? preferred)
    {
        var models = Settings.ParseSupportedModels(SupportedModels.Text);
        SupportedModelsPlaceholder.Visibility = SupportedModels.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _syncingModels = true;
        try
        {
            Model.Items.Clear();
            foreach (var item in models) Model.Items.Add(item);
            if (models.Length == 0)
            {
                Model.SelectedItem = null;
            }
            else if (preferred != null && Array.IndexOf(models, preferred) >= 0)
            {
                Model.SelectedItem = preferred;
            }
            else
            {
                Model.SelectedItem = models[0];
            }
        }
        finally { _syncingModels = false; }
    }

    private void SupportedModelsChanged(object sender, TextChangedEventArgs e)
    {
        _modelsEdited = true;
        SyncModelChoices(_current.Model);
        CancelValidation();
        ValidateStatus.Text = "";
        UpdateValidationButton();
    }

    private void ModelSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingModels) return;
        _modelsEdited = true;
        CancelValidation();
        ValidateStatus.Text = "";
        UpdateValidationButton();
        CommitModels();
    }

    private bool Commit(Settings next, TextBlock error)
    {
        if (next == _current) return true;
        if (!next.HasEnabledService)
        {
            error.Text = "请至少启用一项服务";
            return false;
        }
        try
        {
            _save(next);
            _current = next;
            error.Text = "";
            return true;
        }
        catch (InvalidOperationException exception)
        {
            error.Text = exception.Message;
            return false;
        }
    }

    private void BindSwitch(CheckBox box, bool initial, TextBlock error, Func<bool, Settings> change)
    {
        box.IsChecked = initial;
        box.Checked += Changed;
        box.Unchecked += Changed;
        void Changed(object sender, RoutedEventArgs e)
        {
            bool value = box.IsChecked == true;
            if (!Commit(change(value), error)) box.IsChecked = !value;
        }
    }

    private void BindShortcut(TextBox box, string previous, TextBlock error, Func<string, Settings> change)
    {
        box.Text = previous;
        box.TextChanged += (_, _) =>
        {
            if (Commit(change(box.Text), error)) previous = box.Text;
            else box.Text = previous;
        };
    }

    private void ServiceFieldLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_syncingSecret) return;
        // Mouse clicks commit in the action handler so a failed save stops the request.
        // Tabbing to the same button still ends the edit, even if the button is never pressed.
        if (Mouse.LeftButton == MouseButtonState.Pressed &&
            (e.NewFocus == FetchModelsButton || e.NewFocus == ValidateDeepSeek || e.NewFocus == ToggleSecret)) return;
        if (sender == SupportedModels) CommitModels();
        else CommitKey();
    }

    private bool CommitKey()
    {
        if (!_keyEdited) return true;
        _keyEdited = false;
        if (Commit(_current with { ApiKey = CurrentApiKey }, DeepSeekError)) return true;
        HideSecret();
        Secret.Password = _current.ApiKey;
        _keyEdited = false;
        return false;
    }

    private bool CommitModels() =>
        !_modelsEdited || SaveModels(SupportedModels.Text, CurrentModel, DeepSeekError);

    private bool SaveModels(string text, string preferred, TextBlock error)
    {
        string list = text.Trim();
        var choices = Settings.ParseSupportedModels(list);
        // StreamService.resolvedModel keeps an explicitly empty catalog empty.
        if (choices.Length == 0) list = "";
        string model = choices.Contains(preferred, StringComparer.Ordinal) ? preferred : choices.FirstOrDefault() ?? "";
        bool saved = Commit(_current with { SupportedModels = list, Model = model }, error);
        if (SupportedModels.Text != _current.SupportedModels) SupportedModels.Text = _current.SupportedModels;
        if (CurrentModel != _current.Model) SyncModelChoices(_current.Model);
        _modelsEdited = false;
        return saved;
    }

    private bool CommitServiceEdits() => CommitKey() && CommitModels();

    private void RestoreCopySettings()
    {
        _restoringCopy = true;
        CopyMode.SelectedIndex = (int)_current.CopyMode;
        CopyApps.Text = _current.AutoCopyApps;
        CopyError.Visibility = Visibility.Collapsed;
        _restoringCopy = false;
    }

    private void CopyModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_restoringCopy) return;
        CopyError.Visibility = Visibility.Collapsed;
        // The user has to choose an executable before automatic copying can be enabled.
        if (CopyMode.SelectedIndex == (int)SelectionCopyMode.Automatic && string.IsNullOrWhiteSpace(CopyApps.Text))
            return;
        CommitCopySettings();
    }

    private bool CommitCopySettings()
    {
        if (_restoringCopy || !IsSheetOpen || CopySheetBody.Visibility != Visibility.Visible) return true;
        var mode = (SelectionCopyMode)CopyMode.SelectedIndex;
        string apps = _current.AutoCopyApps;
        if (mode == SelectionCopyMode.Automatic)
        {
            var names = Settings.ApplicationNames(CopyApps.Text);
            if (names.Length == 0 || !names.All(Settings.ValidApplicationName))
            {
                CopyError.Visibility = Visibility.Visible;
                return false;
            }
            apps = string.Join(", ", names.Distinct(StringComparer.OrdinalIgnoreCase));
        }
        if (!Commit(_current with { CopyMode = mode, AutoCopyApps = apps }, SheetError))
        {
            RestoreCopySettings();
            return false;
        }
        CopyApps.Text = apps;
        return true;
    }

    private void CloseSettings(object sender, RoutedEventArgs e) => Close();

    internal bool TryCloseForLookup()
    {
        if (IsActive || IsSheetOpen || !IsVisible) return false;
        Close();
        return !IsVisible;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!CommitServiceEdits()) e.Cancel = true;
        if (IsSheetOpen && CopySheetBody.Visibility == Visibility.Visible) CommitCopySettings();
        base.OnClosing(e);
    }
}
