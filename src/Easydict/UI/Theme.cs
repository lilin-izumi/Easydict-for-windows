using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Easydict.UI;

internal static class Theme
{
    // Easydict/View/Appearance/QueryColors.swift
    public static void Apply(string name)
    {
        bool dark = name == "Dark" || name == "System" &&
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                              "AppsUseLightTheme", 1) is 0;
        void Set(string key, string light, string night)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
            brush.Freeze();
            Application.Current.Resources[key] = brush;
        }
        Set("Panel", "#FFFFFF", "#232325");
        Set("Input", "#F4F4F4", "#303132");
        Set("Header", "#F1F1F1", "#2C2D2E");
        Set("Result", "#F6F6F6", "#303132");
        Set("Ink", "#262626", "#E0E0E0");
        Set("Faint", "#76767A", "#ACACB0");
        Set("Tint", "#121212", "#FFFFFF");
        Set("Accent", "#006BDF", "#5EACFF");
        Set("Hover", "#13000000", "#20FFFFFF");
        Set("Chip", "#E7E7E9", "#404143");
        Set("Edge", "#25000000", "#30FFFFFF");
    }
}
