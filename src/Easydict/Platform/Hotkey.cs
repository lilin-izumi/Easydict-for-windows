using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using Easydict.Preferences;

namespace Easydict.Platform;

internal enum Shortcut { Input, Select, Pasteboard, Screenshot, SilentOcr }

internal sealed class GlobalHotkeys : IDisposable
{
    private sealed record Binding(int Id, string Key, Shortcut Command);
    private readonly HwndSource _source;
    private readonly Action<Shortcut, string> _invoke;
    private List<Binding> _active = [];

    internal GlobalHotkeys(Action<Shortcut, string> invoke)
    {
        _invoke = invoke;
        _source = new HwndSource(new HwndSourceParameters("Easydict.Shortcuts")
            { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        _source.AddHook(Receive);
    }

    internal string Registered(Shortcut command) =>
        _active.FirstOrDefault(b => b.Command == command)?.Key ?? "";

    internal static (uint Modifiers, uint VirtualKey) Parse(string shortcut)
    {
        var parts = shortcut.Split('+');
        uint flags = 0;
        for (int i = 0; i < parts.Length - 1; i++)
            flags |= parts[i] switch { "Ctrl" => 2u, "Alt" => 1u, "Shift" => 4u, _ => throw InvalidKey() };
        var token = parts[^1];
        if (token.Length == 1 && char.IsAsciiDigit(token[0])) token = "D" + token;
        if (!Enum.TryParse<Key>(token, out var key) ||
            (key is not (>= Key.F1 and <= Key.F24) &&
            ((flags & 3) == 0 || key is not (>= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9))))
            throw InvalidKey();
        return (flags, (uint)KeyInterop.VirtualKeyFromKey(key));
    }

    private static InvalidOperationException InvalidKey() => new("快捷键无效");

    // Acquire new combinations before retiring old ones. Reuse registrations when
    // swapping shortcuts. At startup keep the available actions if one key is busy.
    internal void Register(Settings settings, Action<string>? warn = null, Settings? previous = null)
    {
        var next = new List<Binding>();
        var assigned = new HashSet<string>();
        try
        {
            Add(settings.Hotkey, Shortcut.Input, previous?.Hotkey);
            Add(settings.SelectHotkey, Shortcut.Select, previous?.SelectHotkey);
            Add(settings.PasteboardHotkey, Shortcut.Pasteboard, previous?.PasteboardHotkey);
            Add(settings.ScreenshotHotkey, Shortcut.Screenshot, previous?.ScreenshotHotkey);
            Add(settings.OcrHotkey, Shortcut.SilentOcr, previous?.OcrHotkey);
        }
        catch
        {
            ReleaseUnused(next, _active);
            throw;
        }
        ReleaseUnused(_active, next);
        _active = next;

        void Add(string key, Shortcut command, string? oldKey)
        {
            if (key.Length == 0) return;
            try
            {
                if (!assigned.Add(key)) throw new InvalidOperationException($"快捷键 {key} 重复，请更换快捷键");
                // An unavailable shortcut from startup must not block a different binding.
                if (key == oldKey && !_active.Any(b => b.Command == command)) return;
                var existing = _active.FirstOrDefault(b => b.Key == key);
                if (existing != null) { next.Add(existing with { Command = command }); return; }
                var (mods, vk) = Parse(key);
                int id = 1;
                while (_active.Any(b => b.Id == id) || next.Any(b => b.Id == id)) id++;
                if (!RegisterHotKey(_source.Handle, id, mods | 0x4000, vk))
                    throw new InvalidOperationException($"无法注册 {key}，请更换快捷键");
                next.Add(new Binding(id, key, command));
            }
            catch (InvalidOperationException e) when (warn != null) { warn(e.Message); }
        }
    }

    private void ReleaseUnused(List<Binding> previous, List<Binding> keep)
    {
        foreach (var binding in previous)
            if (!keep.Any(b => b.Id == binding.Id)) UnregisterHotKey(_source.Handle, binding.Id);
    }

    private IntPtr Receive(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        if (msg == 0x312 && _active.FirstOrDefault(b => b.Id == wp) is { } key)
        {
            handled = true;
            _invoke(key.Command, key.Key);
        }
        return 0;
    }

    public void Dispose()
    {
        ReleaseUnused(_active, []);
        _source.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint hwnd, int id, uint mods, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hwnd, int id);
}
