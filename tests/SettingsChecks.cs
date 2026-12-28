using System;
using System.IO;
using System.Linq;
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
            if (defaults != new Settings() || File.Exists(path) || !defaults.AutoCheckUpdates || defaults.SelectedTab != "general")
                throw new InvalidOperationException("Missing file did not return clean defaults.");
            if (defaults.MinSelectionLength != 1 || defaults.ExcludeChinese || defaults.ExcludeEnglish ||
                defaults.FontSizeIndex != 0 || defaults.AutoCopyFirst || defaults.AutoQueryPastedText ||
                !defaults.AutoQuerySelectedText || defaults.ClickQuery || defaults.CopyMode != SelectionCopyMode.Off ||
                defaults.AutoCopyApps != "" ||
                defaults.ReplaceNewlineWithSpace || !defaults.RemoveCodeComments || !defaults.AutoSplitWords)
                throw new InvalidOperationException("Default query or selection preferences differ from Easydict.");

            if (!defaults.YoudaoEnabled || defaults.BingEnabled || defaults.GoogleEnabled || defaults.DeepSeekEnabled ||
                defaults.ServiceOrder != Settings.DefaultServiceOrder)
                throw new InvalidOperationException("Default enabled services or order differ from Easydict.");

            if (defaults.Hotkey != "Alt+A" || defaults.SelectHotkey != "Alt+D" || defaults.PasteboardHotkey != "" ||
                defaults.ScreenshotHotkey != "Alt+S" || defaults.OcrHotkey != "Alt+Shift+S" ||
                !defaults.AutoQueryOcrText || defaults.AutoCopyOcrText ||
                defaults.SupportedModels != Settings.DefaultSupportedModels)
                throw new InvalidOperationException("Shortcut, OCR or model defaults differ from Easydict.");

            File.WriteAllText(path, """{"Hotkey":"Ctrl+Alt+T","FollowMouse":true}""");
            if (Settings.LoadFrom(path) != (defaults with { FollowMouse = true }))
                throw new InvalidOperationException("The old input default should migrate.");
            File.WriteAllText(path, """{"Hotkey":"Alt+X"}""");
            if (Settings.LoadFrom(path).Hotkey != "Alt+X")
                throw new InvalidOperationException("Migration reset a custom shortcut.");
            File.WriteAllText(path, """{"Hotkey":"Alt+D"}""");
            if (Settings.LoadFrom(path).SelectHotkey != "")
                throw new InvalidOperationException("SelectHotkey default collided with an existing Alt+D shortcut.");
            (defaults with { Hotkey = "Ctrl+Alt+T" }).SaveTo(path);
            if (Settings.LoadFrom(path).Hotkey != "Ctrl+Alt+T")
                throw new InvalidOperationException("Migration must not repeat.");

            // Legacy files with an API key but no DeepSeekEnabled property should keep DeepSeek active.
            var withKey = defaults with { ApiKey = Guid.NewGuid().ToString("N"), DeepSeekEnabled = false };
            withKey.SaveTo(path);
            if (Settings.LoadFrom(path).DeepSeekEnabled)
                throw new InvalidOperationException("Explicit DeepSeekEnabled=false was overwritten.");
            var legacyKeyJson = File.ReadAllText(path).Replace("\"DeepSeekEnabled\": false,", "");
            File.WriteAllText(path, legacyKeyJson);
            if (!Settings.LoadFrom(path).DeepSeekEnabled)
                throw new InvalidOperationException("Legacy API key did not migrate to DeepSeekEnabled=true.");

            // Legacy files with a custom Model but no SupportedModels property should include that model.
            File.WriteAllText(path, """{"Model":"deepseek-chat"}""");
            if (!Settings.ParseSupportedModels(Settings.LoadFrom(path).SupportedModels).Contains("deepseek-chat"))
                throw new InvalidOperationException("Legacy custom model was not added to SupportedModels.");

            var settings = defaults with
            {
                ApiKey = Guid.NewGuid().ToString("N"), Model = "deepseek-v4-pro",
                SupportedModels = "deepseek-flash, deepseek-v4-pro, deepseek-chat", Hotkey = "Alt+T",
                SelectHotkey = "Alt+Q", PasteboardHotkey = "Alt+V",
                ScreenshotHotkey = "F4", OcrHotkey = "Alt+F5", AutoQueryOcrText = false, AutoCopyOcrText = true,
                SelectionEnabled = false, AutoQuerySelectedText = false, ClickQuery = true,
                CopyMode = SelectionCopyMode.Automatic, AutoCopyApps = "Example.exe",
                Theme = "Dark", PanelWidth = 512.5, SelectedTab = "selection",
                MinSelectionLength = 17, ExcludeChinese = true, ExcludeEnglish = true,
                FontSizeIndex = 3, AutoCopyFirst = true, AutoQueryPastedText = true,
                ReplaceNewlineWithSpace = true, RemoveCodeComments = false, AutoSplitWords = false,
                StartAtLogin = true, FollowMouse = true, AutoCheckUpdates = false,
                YoudaoEnabled = false, BingEnabled = true, GoogleEnabled = true, DeepSeekEnabled = true,
                ServiceOrder = "DeepSeek,Google,Bing,Youdao"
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

            if (Settings.NormalizeServiceOrder("Google, unknown, Google, Bing") != "Google,Bing,Youdao,DeepSeek")
                throw new InvalidOperationException("Service order normalization failed.");

            if ((defaults with { FontSizeIndex = -1 }).FontSizeIndex != 0 ||
                (defaults with { FontSizeIndex = 5 }).FontSizeIndex != 4)
                throw new InvalidOperationException("Invalid font scale.");
            File.WriteAllText(path, """{"MinSelectionLength":-1}""");
            if (Settings.LoadFrom(path).MinSelectionLength != 1)
                throw new InvalidOperationException("Negative selection length was not clamped.");
            File.WriteAllText(path, """{"MinSelectionLength":999}""");
            if (Settings.LoadFrom(path).MinSelectionLength != 50)
                throw new InvalidOperationException("Excessive selection length was not clamped.");
            File.WriteAllText(path, """{"CopyMode":99,"AutoCopyApps":"Example.exe"}""");
            if (Settings.LoadFrom(path).CopyMode != SelectionCopyMode.Off)
                throw new InvalidOperationException("Unknown copy mode must fail closed.");
        }
        finally
        {
            File.Delete(path);
            folder.Delete();
        }
    }
}
