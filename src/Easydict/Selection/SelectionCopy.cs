// Windows counterpart of Feature/Selection/SelectionCopy.swift.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using Easydict.Preferences;

namespace Easydict.Selection;

internal static class SelectionCopy
{
    private static int _busy;

    internal static async Task<SelectionRead> ReadAsync(SelectionRequest request, Settings settings, Func<bool> current)
    {
        if (Application.Current?.MainWindow is not { } panel) return new(SelectionStatus.CopyBlocked);
        nint owner = new WindowInteropHelper(panel).Handle;
        if (owner == 0 || Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            return new(SelectionStatus.ClipboardBusy);
        long start = Environment.TickCount64;
        bool Active() => current() && Environment.TickCount64 - start < 900;
        var pending = Task.Run(() =>
        {
            try { return TryCopy(request, settings, Active, owner); }
            catch (Exception e) when (e is COMException or Win32Exception or InvalidOperationException
                or ElementNotAvailableException or ArgumentException or NotSupportedException or UnauthorizedAccessException)
            {
                return new SelectionRead(SelectionStatus.CopyBlocked);
            }
            finally { Volatile.Write(ref _busy, 0); }
        });
        // A blocked provider or delayed clipboard renderer must not block the UI.
        // The worker still owns the clipboard transaction until cleanup finishes.
        try { return await pending.WaitAsync(TimeSpan.FromMilliseconds(1400)); }
        catch (TimeoutException) { return new(SelectionStatus.Timeout); }
    }

    private static SelectionRead TryCopy(SelectionRequest request, Settings settings, Func<bool> active, nint owner)
    {
        nint window = request.Window;
        uint thread = MouseInput.GetWindowThreadProcessId(window, out uint pid);
        if (!active() || thread == 0 || pid == 0 || pid == Environment.ProcessId || IsConsole(window))
            return new(SelectionStatus.CopyBlocked);
        if (request.Gesture != SelectionGesture.Shortcut)
        {
            using var process = Process.GetProcessById((int)pid);
            if (!settings.AllowsAutoCopy(process.ProcessName + ".exe")) return new(SelectionStatus.CopyBlocked);
        }

        // Wait for the user's own shortcut (or Shift extension) to finish.
        for (int i = 0; i < 35 && active() && !KeysReleased(); i++) Thread.Sleep(10);
        nint focused = FocusedWindow(thread);
        if (!active() || !KeysReleased() || focused == 0 || MouseInput.RootWindow(focused) != window ||
            IsConsole(focused)) return new(SelectionStatus.CopyBlocked);
        var element = AutomationElement.FocusedElement;
        if (element == null || !SelectionReader.BelongsTo(element, window, active) || element.Current.IsPassword ||
            element.Current.ProcessId == Environment.ProcessId) return new(SelectionStatus.Protected);
        if (element.Current.ControlType == ControlType.Edit ||
            element.TryGetCurrentPattern(TextPattern.Pattern, out _))
            return new(SelectionStatus.CopyBlocked);

        bool Current() => active() && MouseInput.Foreground == window && FocusedWindow(thread) == focused &&
            (request.Gesture == SelectionGesture.Shortcut || (MouseInput.ExternalWindowAt(request.Anchor) == window &&
                MouseInput.ExternalWindowAt(request.Release) == window));

        int command = CopyCommand(window);
        if (command == 0 && HasCopyHotkey(settings)) return new(SelectionStatus.CopyBlocked);
        return SelectionClipboard.Capture(new SelectionClipboard(owner), pid, Current, () =>
        {
            if (!KeysReleased() || !Current()) return false;
            if (command == 0) return SendCopy();
            // Never retry a timed-out WM_COMMAND with another copy.
            SendMessageTimeoutW(window, 0x111, command, 0, 0x22, 180, out _);
            return true;
        });
    }

    private static bool HasCopyHotkey(Settings settings) =>
        settings.SelectHotkey == "Ctrl+C" || settings.Hotkey == "Ctrl+C" || settings.ScreenshotHotkey == "Ctrl+C" ||
        settings.OcrHotkey == "Ctrl+C" || settings.PasteboardHotkey == "Ctrl+C";

    private static bool KeysReleased() => !MouseInput.KeyDown(0x10) && !MouseInput.KeyDown(0x11) &&
        !MouseInput.KeyDown(0x12) && !MouseInput.KeyDown(0x5B) && !MouseInput.KeyDown(0x5C) &&
        !MouseInput.KeyDown('C') && !MouseInput.KeyDown(1) && !MouseInput.KeyDown(2);

    private static bool IsConsole(nint window)
    {
        var name = new StringBuilder(128);
        return GetClassNameW(window, name, name.Capacity) == 0 ||
            name.ToString() is "ConsoleWindowClass" or "CASCADIA_HOSTING_WINDOW_CLASS" or "PseudoConsoleWindow";
    }

    private static nint FocusedWindow(uint thread)
    {
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        return GetGUIThreadInfo(thread, ref info) && (info.Flags & 0x1e) == 0 && info.Capture == 0 ? info.Focus : 0;
    }

    private static int CopyCommand(nint window)
    {
        var menu = GetMenu(window);
        if (menu == 0) return 0;
        var caption = new StringBuilder(128);
        int top = Math.Min(32, GetMenuItemCount(menu));
        for (int i = 0; i < top; i++)
        {
            var popup = GetSubMenu(menu, i);
            if (popup == 0) continue;
            int count = Math.Min(64, GetMenuItemCount(popup));
            for (int j = 0; j < count; j++)
            {
                const uint byPosition = 0x400;
                if (GetMenuStringW(popup, j, caption, caption.Capacity, byPosition) == 0 ||
                    !IsCopyItem(caption.ToString()) || (GetMenuState(popup, j, byPosition) & 3) != 0) continue;
                int id = GetMenuItemID(popup, j);
                if (id is > 0 and <= 0xffff) return id;
            }
        }
        return 0;
    }

    internal static bool IsCopyItem(string caption)
    {
        var parts = caption.Replace("&", "").Split('\t');
        if (parts.Length != 2 || !parts[1].Trim().Equals("Ctrl+C", StringComparison.OrdinalIgnoreCase)) return false;
        return parts[0].Trim().ToLowerInvariant() is "copy" or "复制" or "复制(c)" or "複製" or "複製(c)";
    }

    private static bool SendCopy()
    {
        const ushort ctrl = 0x11;
        Input[] keys = [new(ctrl), new('C'), new('C', true), new(ctrl, true)];
        int size = Marshal.SizeOf<Input>();
        uint sent = SendInput(4, keys, size);
        if (sent is > 0 and < 4) SendInput(2, [new('C', true), new(ctrl, true)], size);
        return sent > 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        internal int Size, Flags;
        internal nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        internal int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input(ushort key, bool up = false)
    {
        internal int Type = 1;
        internal Keyboard Data = new() { Key = key, Flags = up ? 2u : 0u };
        // INPUT's union is sized for MOUSEINPUT, eight bytes larger than KEYBDINPUT.
        private int _padding1 = 0, _padding2 = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Keyboard
    {
        internal ushort Key, Scan;
        internal uint Flags, Time;
        internal nint Extra;
    }

    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint window, [Out] StringBuilder name, int count);
    [DllImport("user32.dll")] private static extern nint GetMenu(nint window);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll")] private static extern nint GetSubMenu(nint menu, int index);
    [DllImport("user32.dll")] private static extern int GetMenuItemID(nint menu, int position);
    [DllImport("user32.dll")] private static extern uint GetMenuState(nint menu, int position, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetMenuStringW(nint menu, int position, [Out] StringBuilder caption, int count, uint flags);
    [DllImport("user32.dll")] private static extern nint SendMessageTimeoutW(nint window, int msg, nint wParam,
        nint lParam, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
}
