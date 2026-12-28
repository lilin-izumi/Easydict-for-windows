using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace Easydict.Preferences;

public enum SelectionCopyMode { Off, Shortcut, Automatic }

// Windows equivalents of Easydict/Configuration/Defaults and its service preferences.
public sealed record Settings
{
    public const string YoudaoServiceId = "Youdao";
    public const string BingServiceId = "Bing";
    public const string GoogleServiceId = "Google";
    public const string DeepSeekServiceId = "DeepSeek";
    public const string DefaultServiceOrder = "Youdao,Bing,Google,DeepSeek";
    public static readonly string[] KnownServices = [YoudaoServiceId, BingServiceId, GoogleServiceId, DeepSeekServiceId];
    public static readonly string[] DeepSeekPresetModels = ["deepseek-flash", "deepseek-v4-pro"];
    public const string DefaultSupportedModels = "deepseek-flash, deepseek-v4-pro";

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
    public string SupportedModels { get; init; } = DefaultSupportedModels;
    // ShortcutManager+Default.swift maps Option to Alt.
    public string Hotkey { get; init; } = "Alt+A";
    public string SelectHotkey { get; init; } = "Alt+D";
    public string PasteboardHotkey { get; init; } = "";
    public string ScreenshotHotkey { get; init; } = "Alt+S";
    public string OcrHotkey { get; init; } = "Alt+Shift+S";
    public bool AutoQueryOcrText { get; init; } = true;
    public bool AutoCopyOcrText { get; init; }
    public string Theme { get; init; } = "System";
    public string SelectedTab { get; init; } = "general";
    public bool SelectionEnabled { get; init; } = true;
    public SelectionCopyMode CopyMode { get; init => field = Enum.IsDefined(value) ? value : SelectionCopyMode.Off; }
    public string AutoCopyApps { get; init; } = "";
    public bool AutoQuerySelectedText { get; init; } = true;
    public bool ClickQuery { get; init; }
    public int MinSelectionLength { get; init => field = Math.Clamp(value, 1, 50); } = 1;
    public bool ExcludeChinese { get; init; }
    public bool ExcludeEnglish { get; init; }
    public bool AutoCopyFirst { get; init; }
    public bool AutoQueryPastedText { get; init; }
    public bool ReplaceNewlineWithSpace { get; init; }
    public bool RemoveCodeComments { get; init; } = true;
    public bool AutoSplitWords { get; init; } = true;
    public int FontSizeIndex { get; init => field = Math.Clamp(value, 0, 4); }
    public bool FollowMouse { get; init; }
    public bool StartAtLogin { get; init; }
    public bool AutoCheckUpdates { get; init; } = true;
    public double PanelWidth { get; init; } = 420;
    // Match upstream ServiceStore defaults: only Youdao is enabled out of the box among our built-in providers.
    public bool YoudaoEnabled { get; init; } = true;
    public bool BingEnabled { get; init; }
    public bool GoogleEnabled { get; init; }
    public bool DeepSeekEnabled { get; init; }
    public string ServiceOrder { get; init => field = NormalizeServiceOrder(value); } = DefaultServiceOrder;

    [JsonIgnore]
    public bool HasEnabledService => YoudaoEnabled || BingEnabled || GoogleEnabled || DeepSeekEnabled;

    public string[] GetServiceOrder() => ServiceOrder.Split(',');

    // Exact executable names only. A blank list never enables automatic copying.
    internal static string[] ApplicationNames(string value) =>
        value.Split([',', '，', ';', '；', '\n', '\r'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    internal static bool ValidApplicationName(string name) =>
        name.Length > 4 && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    internal bool AllowsAutoCopy(string name) =>
        SelectionEnabled && CopyMode == SelectionCopyMode.Automatic && ValidApplicationName(name) &&
        ApplicationNames(AutoCopyApps).Contains(name, StringComparer.OrdinalIgnoreCase);

    public bool IsServiceEnabled(string id) => id switch
    {
        YoudaoServiceId => YoudaoEnabled,
        BingServiceId => BingEnabled,
        GoogleServiceId => GoogleEnabled,
        DeepSeekServiceId => DeepSeekEnabled,
        _ => false
    };

    public static string[] ParseSupportedModels(string? value)
    {
        var list = new List<string>();
        if (!string.IsNullOrWhiteSpace(value))
        {
            foreach (var raw in value.Split([',', '，', '\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (raw.Length > 0 && !list.Contains(raw, StringComparer.Ordinal))
                    list.Add(raw);
            }
        }
        return [.. list];
    }

    public static string NormalizeServiceOrder(string? value)
    {
        var seen = new List<string>(KnownServices.Length);
        if (!string.IsNullOrWhiteSpace(value))
        {
            foreach (var raw in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var match = KnownServices.FirstOrDefault(id => id.Equals(raw, StringComparison.OrdinalIgnoreCase));
                if (match != null && !seen.Contains(match)) seen.Add(match);
            }
        }
        foreach (var id in KnownServices)
            if (!seen.Contains(id)) seen.Add(id);
        return string.Join(',', seen);
    }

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
            // Pre-toggle installs enabled DeepSeek solely by storing an API key.
            if (!document.RootElement.TryGetProperty(nameof(DeepSeekEnabled), out _) && value.ApiKey.Length > 0)
                value = value with { DeepSeekEnabled = true };
            // Keep any previously customized model visible in the SupportedModels list.
            if (!document.RootElement.TryGetProperty(nameof(SupportedModels), out _) &&
                !string.IsNullOrWhiteSpace(value.Model))
            {
                var models = ParseSupportedModels(value.SupportedModels);
                if (!models.Contains(value.Model.Trim(), StringComparer.Ordinal))
                    value = value with { SupportedModels = $"{value.Model.Trim()}, {value.SupportedModels}" };
            }
            // Avoid colliding with an older custom shortcut when introducing Alt+D.
            if (!document.RootElement.TryGetProperty(nameof(SelectHotkey), out _) &&
                (value.Hotkey == "Alt+D" || value.ScreenshotHotkey == "Alt+D" || value.OcrHotkey == "Alt+D"))
                value = value with { SelectHotkey = "" };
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
