using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Easydict.Translation;

namespace Easydict.UI;

public partial class ResultCard : UserControl
{
    private readonly RotateTransform _arrowRotation = new();
    private bool _expanded = true;
    internal event Action? Retry;
    internal event Action? Toggled;
    internal event Action<string>? Speak;

    public ResultCard(string name, string image, string? model = null)
    {
        InitializeComponent();
        var glyph = (FrameworkElement)Arrow.Content;
        glyph.RenderTransformOrigin = new Point(.5, .5);
        glyph.RenderTransform = _arrowRotation;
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
        Word.Visibility = string.IsNullOrEmpty(word) ? Visibility.Collapsed : Visibility.Visible;
        SetPronunciations(phonetic);
        Body.Text = text;
        Body.SetResourceReference(ForegroundProperty, error ? "Faint" : "Ink");
        Busy.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
        RetryButton.Visibility = error ? Visibility.Visible : Visibility.Collapsed;
        Tools.Visibility = error ? Visibility.Collapsed : Visibility.Visible;
        UpdateLayoutState();
    }

    // WordEntryView keeps the regional label and pronunciation together.
    private void SetPronunciations(string? phonetic)
    {
        if (Pronunciations.Children.Count != 0) Pronunciations.Children.Clear();
        if (!string.IsNullOrEmpty(phonetic))
        {
            foreach (var value in phonetic.Split(TranslationResult.PhoneticSeparator, StringSplitOptions.RemoveEmptyEntries))
                Pronunciations.Children.Add(new TextBlock
                {
                    Text = value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0)
                });
        }
        Pronunciations.Visibility = Pronunciations.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateLayoutState()
    {
        bool visible = _expanded && Body.Text.Length != 0;
        if (visible == (Details.Visibility == Visibility.Visible)) return;
        Details.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        HeaderBar.CornerRadius = visible ? new CornerRadius(8,8,0,0) : new CornerRadius(8);
        Arrow.Hint = visible ? "折叠" : "展开";

        // ResultHeaderView.updateArrow follows the displayed body, including the
        // first streamed text. Subsequent tokens leave the current rotation alone.
        double start = _arrowRotation.Angle;
        double end = visible ? -90 : 0;
        _arrowRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        _arrowRotation.Angle = end;
        if (!IsVisible || !SystemParameters.ClientAreaAnimation || start == end) return;
        var duration = TimeSpan.FromMilliseconds(200);
        _arrowRotation.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimationUsingKeyFrames
        {
            Duration = duration,
            FillBehavior = FillBehavior.Stop,
            KeyFrames =
            {
                new LinearDoubleKeyFrame(start, TimeSpan.Zero),
                new SplineDoubleKeyFrame(end, duration, new KeySpline(.42, 0, .58, 1))
            }
        });
    }

    private void Toggle(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _expanded = !_expanded;
        UpdateLayoutState();
        Toggled?.Invoke();
    }

    private void RetryClick(object sender, RoutedEventArgs e) => Retry?.Invoke();
    private void SpeakClick(object sender, RoutedEventArgs e) => Speak?.Invoke(Word.Text.Length == 0 ? Body.Text : Word.Text);
    private void CopyClick(object sender, RoutedEventArgs e) => TextActions.Copy(CopyButton, Body.Text);
}
