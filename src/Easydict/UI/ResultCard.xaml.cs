using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Easydict.UI;

public partial class ResultCard : UserControl
{
    private bool _expanded = true;
    internal event Action? Retry;
    internal event Action? Toggled;
    internal event Action<string>? Speak;

    public ResultCard(string name, string image, string? model = null)
    {
        InitializeComponent();
        Title.Text = name;
        Mark.Source = new BitmapImage(new Uri($"pack://application:,,,/Easydict;component/Resources/{image}.png"));
        Model.Text = model;
        Badge.Visibility = string.IsNullOrWhiteSpace(model) ? Visibility.Collapsed : Visibility.Visible;
        Display("", loading:true);
    }

    internal void Display(string text, string? word = null, string? phonetic = null,
                          bool loading = false, bool error = false)
    {
        Word.Text = word;
        Phonetic.Text = phonetic;
        Word.Visibility = string.IsNullOrEmpty(word) ? Visibility.Collapsed : Visibility.Visible;
        Phonetic.Visibility = string.IsNullOrEmpty(phonetic) ? Visibility.Collapsed : Visibility.Visible;
        Body.Text = text;
        Body.SetResourceReference(ForegroundProperty, error ? "Faint" : "Ink");
        Busy.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
        RetryButton.Visibility = error ? Visibility.Visible : Visibility.Collapsed;
        Tools.Visibility = error ? Visibility.Collapsed : Visibility.Visible;
        UpdateLayoutState();
    }

    private void UpdateLayoutState()
    {
        bool visible = _expanded && Body.Text.Length != 0;
        Details.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        HeaderBar.CornerRadius = visible ? new CornerRadius(8,8,0,0) : new CornerRadius(8);
    }

    private void Toggle(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _expanded = !_expanded;
        Arrow.Icon = _expanded ? "down" : "left";
        Arrow.Hint = _expanded ? "折叠" : "展开";
        UpdateLayoutState();
        Toggled?.Invoke();
    }

    private void RetryClick(object sender, RoutedEventArgs e) => Retry?.Invoke();
    private void SpeakClick(object sender, RoutedEventArgs e) => Speak?.Invoke(Word.Text.Length == 0 ? Body.Text : Word.Text);
    private void CopyClick(object sender, RoutedEventArgs e) => TextActions.Copy(CopyButton, Body.Text);
}
