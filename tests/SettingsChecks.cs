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
            if (defaults != new Settings() || File.Exists(path))
                throw new InvalidOperationException("Missing file did not return clean defaults.");

            var settings = defaults with
            {
                ApiKey = Guid.NewGuid().ToString("N"), Model = "test-model", Hotkey = "Alt+T",
                SelectionEnabled = false, Theme = "Dark", PanelWidth = 512.5,
                StartAtLogin = true, FollowMouse = true, YoudaoEnabled = false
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

            File.WriteAllText(path, """{"Theme":"Light"}""");
            if (Settings.LoadFrom(path) != (defaults with { Theme = "Light" }))
                throw new InvalidOperationException("Missing fields should retain defaults.");
        }
        finally
        {
            File.Delete(path);
            folder.Delete();
        }
    }
}
