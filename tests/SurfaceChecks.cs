using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Easydict.UI;

namespace Easydict.Tests;

internal static class SurfaceChecks
{
    internal static void Run(bool render)
    {
        foreach (var theme in new[] { "Light", "Dark" })
        {
            Theme.Apply(theme);
            var view = new QuerySurface();
            double empty = Measure(view, 420);
            if (empty < 165 || empty > 200) throw new Exception($"Unexpected empty panel height {empty}");
            if (render) Capture(view, "Input-" + theme);
            var languages = view.LanguageMenu(view.From);
            Measure(languages, 140);
            if (languages.Items.Count != 3 || !((MenuItem)languages.Items[0]).IsChecked ||
                languages.ActualHeight < 100) throw new Exception("Language menu layout");
            if (render) Capture(languages, "Languages-" + theme);
            view.Editor.Text = "Let life be beautiful like summer flowers and death like autumn leaves.";
            if (view.Direction != ("en", "zh-CN")) throw new Exception("English detection");
            var dictionary = new ResultCard("有道词典", "Youdao");
            var model = new ResultCard("DeepSeek", "DeepSeek", "deepseek-flash");
            view.Cards.Children.Add(dictionary);
            view.Cards.Children.Add(model);
            double pending = Measure(view, 420);
            if (Math.Abs(pending - empty - 70) > 1) throw new Exception("Pending card reserved space");
            dictionary.Display("让生命像夏花一样美丽，让死亡像秋叶一样静美。");
            model.Display("生如夏花之绚烂，死如秋叶之静美。");
            var complete = Measure(view, 420);
            if (complete < pending + 100) throw new Exception("Result content clipped");
            if (render) Capture(view, "Query-" + theme);
            view.Editor.Text = "你好，世界";
            if (view.Direction != ("zh-CN","en") || view.Cards.Children.Count != 0) throw new Exception("Stale results");
            view.Editor.Text = "good";
            dictionary.Display("adj. 好的，令人满意的\nn. 益处，好处", "good", "英 /ɡʊd/    美 /ɡʊd/");
            view.Cards.Children.Add(dictionary);
            Measure(view, 360);
            if (render) Capture(view, "Word-" + theme);
        }
        CheckTextLayout();
    }

    private static void CheckTextLayout()
    {
        var view = new QuerySurface();
        // Host the surface so application resource changes reach the existing controls.
        var host = new Window { Content = view };
        try
        {
            view.Editor.Text = "clear 清晰\nclear 清晰";
            var card = new ResultCard("有道词典", "Youdao");
            view.Cards.Children.Add(card);
            card.Display("adj. 清晰的", "clear", "英 /klɪə/");
            for (int step = 0; step <= 4; step++)
            {
                Theme.SetFontSize(step);
                Measure(view, 360);
                double scale = 1 + step * .1;
                if (view.Editor.FontSize != 15 * scale || card.Body.FontSize != view.Editor.FontSize ||
                    card.Word.FontSize != 24 * scale || ((TextBlock)card.Pronunciations.Children[0]).FontSize != 13 * scale ||
                    card.Title.FontSize != 13)
                    throw new Exception($"Unexpected query text sizes at step {step}");

                var editor = view.Editor;
                int second = editor.GetCharacterIndexFromLineIndex(1);
                double pitch = editor.GetRectFromCharacterIndex(second).Y - editor.GetRectFromCharacterIndex(0).Y;
                if (Math.Abs(pitch - 22 * scale) > 1 || Math.Abs(card.Body.ActualHeight - 22 * scale) > 1)
                    throw new Exception($"Unexpected input or result line height at step {step}");
            }

            host.Content = null;
            foreach (double dpi in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                VisualTreeHelper.SetRootDpi(view, new DpiScale(dpi, dpi));
                view.Editor.Clear();
                double empty = Measure(view, 360);
                if (view.Placeholder.Children[1].TranslatePoint(new Point(), view.Placeholder).Y < 1)
                    throw new Exception("Shortcut hint did not wrap at the largest text size");
                view.Editor.Text = "i";
                if (Math.Abs(Measure(view, 360) - empty) > 1)
                    throw new Exception("First keystroke changed the height of the editor");

                view.Cards.Children.Add(card);
                card.Display("adj. 跨学科的", "interdisciplinary", "英 /ˌɪntədɪsəˈplɪnəri/    美 /ˌɪntərˈdɪsəpləneri/");
                Measure(view, 360);
                var group = card.Pronunciations;
                if (group.Children.Count != 2 || group.Children[1].TranslatePoint(new Point(), group).Y < 1)
                    throw new Exception("Pronunciations should wrap as separate groups");
                foreach (TextBlock item in group.Children)
                    if (item.ActualHeight > 1.6 * item.FontSize)
                        throw new Exception("Split pronunciation in a narrow window");
                card.Display("请求超时，请重试", error: true);
                Measure(view, 360);
                if (group.Visibility != Visibility.Collapsed || card.Word.Visibility != Visibility.Collapsed ||
                    card.Body.ExtentHeight > card.Body.ViewportHeight + 1)
                    throw new Exception("Stale word metadata or clipped error text");
            }
        }
        finally
        {
            host.Close();
            Theme.SetFontSize(0);
        }
    }

    private static double Measure(FrameworkElement view, double width)
    {
        view.Width = width;
        view.Measure(new Size(width, double.PositiveInfinity));
        view.Arrange(new Rect(0, 0, width, view.DesiredSize.Height));
        view.UpdateLayout();
        return view.ActualHeight;
    }

    internal static void Capture(FrameworkElement view, string label)
    {
        const double scale = 1.5;
        var output = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth * scale),
            (int)Math.Ceiling(view.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var size = new Rect(0,0,view.ActualWidth,view.ActualHeight);
            var brush = new VisualBrush(view) { AutoLayoutContent = false, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = size };
            context.DrawRectangle(brush, null, size);
        }
        output.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(output));
        Directory.CreateDirectory("artifacts");
        using var file = File.Create(Path.Combine("artifacts", label + ".png"));
        encoder.Save(file);
    }
}
