using System;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Easydict.Platform;

internal sealed class Hotkey : IDisposable
{
    private readonly HwndSource _source;
    private readonly Action _toggle;
    private int _active;
    private string? _key;
    internal string RegisteredShortcut => _key ?? "";

    internal Hotkey(Action toggle)
    {
        _toggle = toggle;
        _source = new HwndSource(new HwndSourceParameters("Easydict.Input")
            { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        _source.AddHook(Receive);
    }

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

    internal void Register(string shortcut)
    {
        if (_key == shortcut) return;
        var (mods, key) = Parse(shortcut);
        int next = _active == 1 ? 2 : 1;
        if (!RegisterHotKey(_source.Handle, next, mods | 0x4000, key))
            throw new InvalidOperationException($"无法注册 {shortcut}，请更换快捷键");
        if (_active != 0) UnregisterHotKey(_source.Handle, _active);
        _active = next;
        _key = shortcut;
    }

    private IntPtr Receive(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        if (msg == 0x312 && wp == _active) { handled = true; _toggle(); }
        return 0;
    }

    public void Dispose()
    {
        if (_active != 0) UnregisterHotKey(_source.Handle, _active);
        _source.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint hwnd, int id, uint mods, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hwnd, int id);
}
