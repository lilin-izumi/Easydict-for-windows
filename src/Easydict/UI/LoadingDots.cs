using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Easydict.UI;

// View/Query/Controls/LoadingDotsView.swift: five 4 pt dots with staggered pulses.
public sealed class LoadingDots : StackPanel
{
    public LoadingDots()
    {
        Orientation = Orientation.Horizontal;
        Width = 52;
        VerticalAlignment = VerticalAlignment.Center;
        for (int i = 0; i < 5; i++)
            Children.Add(new Ellipse
            {
                Width = 4, Height = 4, Margin = new Thickness(3,0,3,0),
                RenderTransformOrigin = new Point(.5,.5), RenderTransform = new ScaleTransform(),
                Fill = new SolidColorBrush(Color.FromRgb(255,142,39))
            });
        IsVisibleChanged += (_, _) => Refresh();
    }

    private void Refresh()
    {
        for (int i = 0; i < Children.Count; i++)
        {
            var dot = (Ellipse)Children[i];
            var scale = (ScaleTransform)dot.RenderTransform;
            if (!IsVisible || !SystemParameters.ClientAreaAnimation)
            {
                dot.BeginAnimation(OpacityProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                dot.Opacity = 1;
                continue;
            }
            var delay = TimeSpan.FromSeconds(.12 * i);
            var duration = new Duration(TimeSpan.FromSeconds(1.28));
            var pulse = new DoubleAnimationUsingKeyFrames
            {
                BeginTime = delay, Duration = duration, RepeatBehavior = RepeatBehavior.Forever,
                KeyFrames =
                {
                    new LinearDoubleKeyFrame(1, TimeSpan.Zero),
                    new LinearDoubleKeyFrame(2, TimeSpan.FromSeconds(.25)),
                    new LinearDoubleKeyFrame(1, TimeSpan.FromSeconds(.5))
                }
            };
            var blink = new DoubleAnimationUsingKeyFrames
            {
                BeginTime = delay, Duration = duration, RepeatBehavior = RepeatBehavior.Forever,
                KeyFrames =
                {
                    new DiscreteDoubleKeyFrame(1, TimeSpan.Zero),
                    new DiscreteDoubleKeyFrame(0, TimeSpan.FromSeconds(.5))
                }
            };
            dot.Opacity = 0;
            dot.BeginAnimation(OpacityProperty, blink);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
        }
    }
}
