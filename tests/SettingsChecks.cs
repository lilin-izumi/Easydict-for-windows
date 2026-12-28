using System;
using System.IO;
using System.Text.Json;
using Easydict.Preferences;

namespace Easydict.Tests;

public static class SettingsChecks
{
    public static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("Easydict-SettingsChecks-");
        string path = Path.Combine(folder.FullName, "settings.json");
        try
        {
            var defaults = Settings.LoadFrom(path);
            if (defaults != new Settings() || File.Exists(path) || !defaults.AutoCheckUpdates)
                throw new InvalidOperationException("Missing file did not return clean defaults.");
            if (defaults.MinSelectionLength != 1 || defaults.ExcludeChinese || defaults.ExcludeEnglish ||
                defaults.FontSizeIndex != 0 || defaults.AutoCopyFirst || defaults.AutoQueryPastedText)
                throw new InvalidOperationException("New preferences changed the default query behavior.");

            if (defaults.Hotkey != "Alt+A" || defaults.ScreenshotHotkey != "Alt+S" ||
                defaults.OcrHotkey != "Alt+Shift+S" || !defaults.AutoQueryOcrText || defaults.AutoCopyOcrText)
                throw new InvalidOperationException("Shortcut or OCR defaults differ from Easydict.");

            File.WriteAllText(path, """{"Hotkey":"Ctrl+Alt+T","FollowMouse":true}""");
            if (Settings.LoadFrom(path) != (defaults with { FollowMouse = true }))
                throw new InvalidOperationException("The old input default should migrate.");
            File.WriteAllText(path, """{"Hotkey":"Alt+X"}""");
            if (Settings.LoadFrom(path).Hotkey != "Alt+X")
                throw new InvalidOperationException("Migration reset a custom shortcut.");
            (defaults with { Hotkey = "Ctrl+Alt+T" }).SaveTo(path);
            if (Settings.LoadFrom(path).Hotkey != "Ctrl+Alt+T")
                throw new InvalidOperationException("Migration must not repeat.");

            var settings = defaults with
            {
                ApiKey = Guid.NewGuid().ToString("N"), Model = "test-model", Hotkey = "Alt+T",
                ScreenshotHotkey = "F4", OcrHotkey = "Alt+F5", AutoQueryOcrText = false, AutoCopyOcrText = true,
                SelectionEnabled = false, Theme = "Dark", PanelWidth = 512.5,
                MinSelectionLength = 17, ExcludeChinese = true, ExcludeEnglish = true,
                FontSizeIndex = 3, AutoCopyFirst = true, AutoQueryPastedText = true,
                StartAtLogin = true, FollowMouse = true, YoudaoEnabled = false, AutoCheckUpdates = false
            };
            // Only persist to the isolated file. Do not call ApplyStartup here.
            settings.SaveTo(path);
            string json = File.ReadAllText(path);
            if (json.Contains(settings.ApiKey) || settings.ToString().Contains(settings.ApiKey))
                throw new InvalidOperationException("The API key was exposed.");
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.TryGetProperty("ApiKey", out _) ||
                !document.RootElement.TryGetProperty("ProtectedApiKey", out _))
                throw new InvalidOperationException("Missing protected key.");
            if (Settings.LoadFrom(path) != settings)
                throw new InvalidOperationException("Settings did not round-trip.");

            defaults.SaveTo(path);
            if (File.ReadAllText(path).Contains("ProtectedApiKey") || Settings.LoadFrom(path) != defaults)
                throw new InvalidOperationException("Clearing the API key failed.");

            File.WriteAllText(path, """{"Theme":"Light","SelectionEnabled":false,"YoudaoEnabled":false}""");
            var legacy = defaults with { Theme = "Light", SelectionEnabled = false, YoudaoEnabled = false };
            if (Settings.LoadFrom(path) != legacy)
                throw new InvalidOperationException("Legacy settings did not retain preferences and new defaults.");

            if ((defaults with { FontSizeIndex = -1 }).FontSizeIndex != 0 ||
                (defaults with { FontSizeIndex = 5 }).FontSizeIndex != 4)
                throw new InvalidOperationException("Invalid font scale.");
            File.WriteAllText(path, """{"MinSelectionLength":-1}""");
            if (Settings.LoadFrom(path).MinSelectionLength != 1)
                throw new InvalidOperationException("Negative selection length was not clamped.");
            File.WriteAllText(path, """{"MinSelectionLength":999}""");
            if (Settings.LoadFrom(path).MinSelectionLength != 50)
                throw new InvalidOperationException("Excessive selection length was not clamped.");
        }
        finally
        {
            File.Delete(path);
            folder.Delete();
        }
    }
}
