using System;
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

        var accent = SystemColors.AccentColor;
        SetColor(resources, "Accent", accent);
        var darkInk = (Color)ColorConverter.ConvertFromString("#121212");
        var accentFg = Contrast(accent, Colors.White) >= Contrast(accent, darkInk) ? Colors.White : darkInk;
        SetColor(resources, "AccentForeground", accentFg);
        var cardSurface = (Color)ColorConverter.ConvertFromString(dark ? "#303132" : "#F4F4F4");
        SetColor(resources, "AccentText", EnsureContrast(accent, cardSurface, dark));
        SetColor(resources, "AccentTint", Color.FromArgb(dark ? (byte)62 : (byte)36, accent.R, accent.G, accent.B));

        if (!Application.Current.Resources.Contains("QueryFontSize")) SetFontSize(0);
        Set("Hover", "#13000000", "#20FFFFFF");
        Set("Hairline", "#14000000", "#18FFFFFF");
        Set("Track", "#C6C6CA", "#636368");
        Set("SegmentFill", "#FFFFFF", "#656568");
        Set("InlineBtnFill", "#FFFFFF", "#404144");
        Set("InlineBtnBorder", "#16000000", "#12FFFFFF");
        Set("SheetBackdrop", "#32000000", "#58000000");
        Set("BadgeKeyText", "#C26D00", "#FFA33D");
        Set("BadgeKeyFill", "#1EF59E0B", "#26FFA33D");
        Set("BadgeKeyBorder", "#48D97706", "#50FFA33D");
        Set("BadgeNoneFill", "#1676767A", "#22ACACB0");
        Set("BadgeNoneBorder", "#3676767A", "#40ACACB0");
        Set("ErrorText", "#BD3025", "#FF8980");
        Set("SuccessText", "#1E8E3E", "#5DD37E");
        Set("Chip", "#E7E7E9", "#404143");
        Set("Edge", "#25000000", "#30FFFFFF");
    }

    private static void SetColor(ResourceDictionary resources, string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        resources[key] = brush;
    }

    // Keep the user's Windows accent hue while lifting or deepening text-only controls
    // so they remain legible on grouped cards in both light and dark themes.
    internal static Color EnsureContrast(Color color, Color surface, bool dark, double minimum = 4.5)
    {
        if (Contrast(color, surface) >= minimum) return color;
        var target = dark ? Colors.White : Colors.Black;
        for (int step = 1; step <= 20; step++)
        {
            double t = step / 20.0;
            var candidate = Color.FromRgb(
                (byte)Math.Round(color.R + (target.R - color.R) * t),
                (byte)Math.Round(color.G + (target.G - color.G) * t),
                (byte)Math.Round(color.B + (target.B - color.B) * t));
            if (Contrast(candidate, surface) >= minimum) return candidate;
        }
        return target;
    }

    internal static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte value)
        {
            double s = value / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
