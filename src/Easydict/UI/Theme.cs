using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Easydict.UI;

internal static class Theme
{
    // AppConfiguration.fontSizes uses five steps, from 100% to 140%.
    public static void SetFontSize(int index)
    {
        var scale = 1 + index * .1;
        var resources = Application.Current.Resources;
        resources["QueryFontSize"] = 15 * scale;
        resources["QueryLineHeight"] = 22 * scale;
        resources["HeadwordFontSize"] = 24 * scale;
        resources["PhoneticFontSize"] = 13 * scale;
    }

    // Easydict/View/Appearance/QueryColors.swift
    public static void Apply(string name, ResourceDictionary? resources = null)
    {
        resources ??= Application.Current.Resources;
        bool dark = name == "Dark" || name == "System" &&
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                              "AppsUseLightTheme", 1) is 0;
        void Set(string key, string light, string night)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
            brush.Freeze();
            resources[key] = brush;
        }
        Set("Panel", "#FFFFFF", "#232325");
        Set("Input", "#F4F4F4", "#303132");
        Set("Header", "#F1F1F1", "#2C2D2E");
        Set("Result", "#F6F6F6", "#303132");
        Set("Ink", "#262626", "#E0E0E0");
        Set("Faint", "#76767A", "#ACACB0");
        Set("Tint", "#121212", "#FFFFFF");
        Set("Link", "#007AFF", "#007AFF");
        resources["Accent"] = SystemColors.AccentColorBrush;
        if (!Application.Current.Resources.Contains("QueryFontSize")) SetFontSize(0);
        Set("Hover", "#13000000", "#20FFFFFF");
        Set("Hairline", "#18000000", "#22FFFFFF");
        Set("Track", "#C6C6CA", "#636368");
        Set("SegmentFill", "#FFFFFF", "#656568");
        Set("ErrorText", "#BD3025", "#FF8980");
        Set("Chip", "#E7E7E9", "#404143");
        Set("Edge", "#25000000", "#30FFFFFF");
    }
}
