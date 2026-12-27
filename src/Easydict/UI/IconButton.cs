using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Easydict.UI;

// Draw at 16 DIP. These paths avoid a dependency on SF Symbols or an icon font.
public sealed class IconButton : Button
{
    public IconButton()
    {
        Width = Height = 24;
        SetResourceReference(StyleProperty, "Plain");
        IsTabStop = false;
    }

    public string Icon
    {
        get => (string)Tag;
        set
        {
            Tag = value;
            string data = value switch
            {
                "sound" => "M2,9 H6 L11,5 V19 L6,15 H2 Z M15,8 Q19,12 15,16 M18,5 Q25,12 18,19",
                "copy" => "M4 8 H13 Q15 8 15 10 V19 Q15 21 13 21 H4 Q2 21 2 19 V10 Q2 8 4 8 Z M7 5 V4 Q7 3 9 3 H19 Q21 3 21 5 V14 Q21 16 19 16 H18",
                "check" => "M3 12 L9 18 L21 5",
                "clear" => "M2,12 A10,10 0 1 1 22,12 A10,10 0 1 1 2,12 Z M8,8 L16,16 M8,16 L16,8",
                "swap" => "M3 8 H21 L16 3 M21 16 H3 L8 21",
                "pin" => "M7,3 L19,3 L17,6 L17,11 L21,15 L3,15 L7,11 Z M12,15 V22",
                "settings" => "M5,3 H19 A3.6,3.6 0 0 1 19,10 H5 A3.6,3.6 0 0 1 5,3 Z M5,14 H19 A3.6,3.6 0 0 1 19,21 H5 A3.6,3.6 0 0 1 5,14 Z M6,6.5 h1 M17,17.5 h1",
                "down" => "M4 8 L12 16 L20 8",
                "left" => "M15 4 L7 12 L15 20",
                "retry" => "M20 4 V10 H14 M20 10 A8.5 8.5 0 1 0 20 15",
                _ => throw new ArgumentException(value)
            };
            var path = new Path { Data = Geometry.Parse(data), StrokeThickness = 1.8,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round };
            path.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = this });
            if (value == "pin")
            {
                path.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding("Foreground") { Source = this });
                path.RenderTransform = new RotateTransform(34,12,12);
            }
            Content = new Viewbox { Height = 16, Width = 16, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
        }
    }

    public string Hint
    {
        set { ToolTip = value; AutomationProperties.SetName(this, value); }
    }
}
