using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Easydict.UI;

// Port of QueryTable, QueryInputView and LanguageBarView, Easydict 2.31.0.
public partial class QuerySurface : UserControl
{
    internal event Action? Submit;
    internal event Action? TextEdited;
    internal event Action? Pasted;
    internal event Action<string>? Speak;
    private string? _source, _target;
    private bool _reversed;
    private int _editRevision;

    public QuerySurface()
    {
        InitializeComponent();
        DataObject.AddPastingHandler(Editor, OnPasting);
        UpdateEditorState();
    }

    internal string Query => Editor.Text.Trim();
    internal (string Source, string Target) Direction => DirectionFor(Query);
    internal (string Source, string Target) DirectionFor(string text) => Languages.Resolve(text, _source, _target, _reversed);

    private void Edited(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized) return;
        _editRevision++;
        _reversed = false;
        UpdateEditorState();
        Cards.Children.Clear();
        TextEdited?.Invoke();
    }

    private void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.IsDragDrop || e.CommandCancelled ||
            (e.FormatToApply != DataFormats.UnicodeText && e.FormatToApply != DataFormats.Text)) return;

        // WPF raises Pasting before applying the edit. QueryEditor.swift uses the
        // whole editor after paste, including any text around the replaced range.
        var before = Editor.Text;
        int revision = ++_editRevision;
        Dispatcher.InvokeAsync(() =>
        {
            if (e.CommandCancelled || _editRevision != revision + 1 ||
                Editor.Text == before || string.IsNullOrWhiteSpace(Editor.Text)) return;
            Pasted?.Invoke();
        });
    }

    private void UpdateEditorState()
    {
        bool empty = string.IsNullOrWhiteSpace(Editor.Text);
        // A two-line hint must not shrink the input area on the first keystroke.
        Placeholder.Visibility = Editor.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        Clear.Visibility = Editor.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Read.IsEnabled = Copy.IsEnabled = !empty;
        Chip.Visibility = empty || _source != null ? Visibility.Collapsed : Visibility.Visible;
        var (from, to) = Direction;
        Detected.Text = Languages.Name(from);
        SetLanguage(From, _source != null ? Languages.Name(from) : "自动检测", empty && _source == null ? null : from);
        SetLanguage(To, _target != null ? Languages.Name(to) : "自动选择", empty && _target == null ? null : to);
    }

    private void SetLanguage(Button button, string label, string? code)
    {
        var accessibleName = code == null ? label : label + " " + Languages.Name(code);
        if (button.Tag as string == accessibleName) return;
        button.Tag = accessibleName;
        button.ToolTip = accessibleName;
        System.Windows.Automation.AutomationProperties.SetName(button, accessibleName);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = "▾  " + label });
        if (code != null)
        {
            var flag = new Image { Width = 16, Height = 11, Margin = new Thickness(6,0,0,0) };
            flag.SetResourceReference(Image.SourceProperty, code == "en" ? "EnglishFlag" : "ChineseFlag");
            row.Children.Add(flag);
        }
        button.Content = row;
    }

    private void EditorKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
        e.Handled = true;
        if (Query.Length != 0) Submit?.Invoke();
    }

    private void ClearClick(object sender, RoutedEventArgs e) { Editor.Clear(); Editor.Focus(); }
    private void ReadClick(object sender, RoutedEventArgs e) => Speak?.Invoke(Query);
    private void CopyClick(object sender, RoutedEventArgs e) => TextActions.Copy(Copy, Editor.Text);

    private void ShowOptions(object sender, RoutedEventArgs e)
    {
        LanguageMenu((Button)sender).IsOpen = true;
    }

    internal ContextMenu LanguageMenu(Button button)
    {
        bool source = button == From;
        var menu = new ContextMenu
        {
            PlacementTarget = button, Placement = PlacementMode.Bottom, VerticalOffset = -6,
            Style = (Style)FindResource("LanguageMenu")
        };
        foreach (string? value in new string?[] { null, "en", "zh-CN" })
        {
            var item = new MenuItem
            {
                Header = value == null ? (source ? "自动检测" : "自动选择") : Languages.Name(value),
                IsChecked = (source ? _source : _target) == value
            };
            item.Click += (_, _) =>
            {
                if (source) { _source = value; if (_target == value) _target = null; }
                else { _target = value; if (_source == value) _source = null; }
                _reversed = false;
                RefreshDirection();
            };
            menu.Items.Add(item);
        }
        return menu;
    }

    internal void Swap(object? sender, RoutedEventArgs? e)
    {
        if (_source == null && _target == null) _reversed = !_reversed;
        else (_source, _target) = (_target, _source);
        RefreshDirection();
    }

    private void RefreshDirection()
    {
        UpdateEditorState();
        if (Query.Length != 0) Submit?.Invoke();
    }
}

internal static class Languages
{
    internal static (string, string) Resolve(string text, string? from, string? to, bool reverse)
    {
        if (from == null && to != null) from = Other(to);
        if (from == null)
        {
            int chinese = 0, latin = 0;
            foreach (var c in text)
            {
                if (c is >= '\u3400' and <= '\u9fff') chinese++;
                else if (char.IsAsciiLetter(c)) latin++;
            }
            from = chinese > 0 && chinese * 3 >= latin ? "zh-CN" : "en";
        }
        to ??= Other(from);
        return reverse ? (to, from) : (from, to);
    }

    private static string Other(string lang) => lang == "en" ? "zh-CN" : "en";
    internal static string Name(string code) => code == "en" ? "英语" : "简体中文";
}
