using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace Easydict.Preferences;

// Windows equivalents of Easydict/Configuration/Defaults and its service preferences.
public sealed record Settings
{
    private const string AppName = "Easydict-for-windows";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        RespectNullableAnnotations = true
    };

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName, "settings.json");

    [JsonIgnore]
    public string ApiKey { get; init; } = "";
    public string Model { get; init; } = "deepseek-flash";
    // ShortcutManager+Default.swift maps Option to Alt.
    public string Hotkey { get; init; } = "Alt+A";
    public string ScreenshotHotkey { get; init; } = "Alt+S";
    public string OcrHotkey { get; init; } = "Alt+Shift+S";
    public bool AutoQueryOcrText { get; init; } = true;
    public bool AutoCopyOcrText { get; init; }
    public string Theme { get; init; } = "System";
    public bool SelectionEnabled { get; init; } = true;
    public int MinSelectionLength { get; init => field = Math.Clamp(value, 1, 50); } = 1;
    public bool ExcludeChinese { get; init; }
    public bool ExcludeEnglish { get; init; }
    public bool AutoCopyFirst { get; init; }
    public bool AutoQueryPastedText { get; init; }
    public int FontSizeIndex { get; init => field = Math.Clamp(value, 0, 4); }
    public bool FollowMouse { get; init; }
    public bool StartAtLogin { get; init; }
    public bool AutoCheckUpdates { get; init; } = true;
    public double PanelWidth { get; init; } = 420;
    public bool YoudaoEnabled { get; init; } = true;

    // Do not let the record's generated diagnostic string expose the service key.
    public override string ToString() => nameof(Settings);

    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private byte[]? ProtectedApiKey
    {
        get
        {
            if (string.IsNullOrEmpty(ApiKey)) return null;
            var bytes = Encoding.UTF8.GetBytes(ApiKey);
            try { return ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        init
        {
            if (value is null) return;
            var bytes = ProtectedData.Unprotect(value, null, DataProtectionScope.CurrentUser);
            try { ApiKey = Encoding.UTF8.GetString(bytes); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
    }

    public static Settings Load() => LoadFrom(SettingsPath);
    public void Save() => SaveTo(SettingsPath);

    public static Settings LoadFrom(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var value = document.RootElement.Deserialize<Settings>(Json)
                ?? throw new InvalidDataException("设置文件为空");
            if (value.Theme is not ("System" or "Light" or "Dark") ||
                !double.IsFinite(value.PanelWidth) || value.PanelWidth <= 0)
                throw new InvalidDataException("窗口设置无效");
            // Only v0.1/v0.2 files lack the screenshot binding. A later explicit
            // choice of Ctrl+Alt+T must survive subsequent launches.
            if (!document.RootElement.TryGetProperty(nameof(ScreenshotHotkey), out _) && value.Hotkey == "Ctrl+Alt+T")
                value = value with { Hotkey = "Alt+A" };
            return value;
        }
        catch (FileNotFoundException) { return new Settings(); }
        catch (DirectoryNotFoundException) { return new Settings(); }
    }

    public void SaveTo(string path)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, Path.GetRandomFileName());
        try
        {
            File.WriteAllBytes(temporary, json);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    private static string StartupCommand =>
        $"\"{Environment.ProcessPath ?? throw new InvalidOperationException("找不到应用路径")}\" --background";

    internal static void RemoveOwnStartup()
    {
        // A portable copy can have registered its own path under the same name.
        using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (string.Equals(run?.GetValue(AppName) as string, StartupCommand, StringComparison.OrdinalIgnoreCase))
            run!.DeleteValue(AppName, throwOnMissingValue: false);
    }

    public void ApplyStartup()
    {
        using var existing = Registry.CurrentUser.OpenSubKey(RunKey);
        var previous = existing?.GetValue(AppName);
        if (!StartAtLogin)
        {
            if (previous is null) return;
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            run?.DeleteValue(AppName, throwOnMissingValue: false);
            return;
        }

        string command = StartupCommand;
        if (previous as string == command) return;
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(AppName, command, RegistryValueKind.String);
    }
}
