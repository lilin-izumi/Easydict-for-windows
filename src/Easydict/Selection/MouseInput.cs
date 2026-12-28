using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Easydict.Selection;

/// <summary>Receive mouse button notifications without intercepting or delaying other applications' input.</summary>
internal sealed class MouseInput : IDisposable
{
    internal enum Button { Down, ShiftDown, Up, Wheel, OtherDown, Dismiss }

    // Windows allows only one raw mouse target per process. Both subscribers
    // live on the application dispatcher, and the last one releases the HWND.
    private static HwndSource? _sink;
    private static event Action<Button, Point, long>? Buttons;
    private Action<Button, Point, long>? _onButton;
    private const uint InputSink = 0x100, Remove = 1;
    private static readonly uint PacketSize = (uint)Marshal.SizeOf<MousePacket>();
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<Header>();

    internal MouseInput(Action<Button, Point, long> onButton)
    {
        _sink ??= CreateSink();
        _onButton = onButton;
        Buttons += Forward;
    }

    private void Forward(Button button, Point point, long time) => _onButton?.Invoke(button, point, time);

    private static HwndSource CreateSink()
    {
        var sink = new HwndSource(new HwndSourceParameters("MouseInput")
        {
            ParentWindow = new nint(-3), // HWND_MESSAGE
            WindowStyle = 0
        });
        sink.AddHook(OnMessage);
        if (RegisterRawInputDevices(new Device(InputSink, sink.Handle), 1, (uint)Marshal.SizeOf<Device>()))
            return sink;
        var error = Marshal.GetLastWin32Error();
        sink.Dispose();
        throw new Win32Exception(error);
    }

    private static nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int WmInput = 0xFF;
        const uint RidInput = 0x10000003;
        if (message != WmInput) return 0;
        uint size = PacketSize;
        if (GetRawInputData(lParam, RidInput, out var data, ref size, HeaderSize) == uint.MaxValue ||
            data.Header.Type != 0 || data.Buttons == 0) return 0;
        // Avoid changing window visibility reentrantly in the raw input handler.
        DispatchButtons(data.Buttons, Cursor, Environment.TickCount64, KeyDown(0x10));
        return 0;
    }

    internal static void DispatchButtons(ushort buttons, Point point, long time, bool shift = false)
    {
        // Snapshot before queuing. A tray click must never reach a menu opened by
        // that same click, even if the dispatcher processes the notification later.
        var notify = Buttons;
        if (_sink == null || notify == null) return;
        const int pressMask = 0x0001 | 0x0004 | 0x0010 | 0x0040 | 0x0100; // left, right, middle, X1, X2
        const int wheelMask = 0x0400 | 0x0800; // vertical and horizontal
        // Raw input reports the physical button even for left-handed users.
        var swapped = GetSystemMetrics(23) != 0;
        var down = swapped ? 4 : 1;
        var up = swapped ? 8 : 2;
        _sink.Dispatcher.InvokeAsync(() =>
        {
            if ((buttons & down) != 0) notify(shift ? Button.ShiftDown : Button.Down, point, time);
            // A single packet can include the last scroll tick and the release.
            if ((buttons & wheelMask) != 0) notify(Button.Wheel, point, time);
            if ((buttons & up) != 0) notify(Button.Up, point, time);
            if ((buttons & pressMask & ~down) != 0) notify(Button.OtherDown, point, time);
            else if ((buttons & ~(down | up | wheelMask)) != 0) notify(Button.Dismiss, point, time);
        }, DispatcherPriority.Input);
    }

    internal static Point Cursor => GetCursorPos(out var p) ? new Point(p.X, p.Y) : new Point(double.NaN, double.NaN);
    internal static nint Foreground => GetForegroundWindow();
    internal static bool KeyDown(int key) => GetAsyncKeyState(key) < 0;
    internal static uint DoubleClickTime => GetDoubleClickTime();
    internal static nint WindowAt(Point point) => WindowFromPoint(new PixelPoint(point));

    internal static nint ExternalWindowAt(Point point)
    {
        var root = RootWindow(WindowAt(point));
        GetWindowThreadProcessId(root, out var pid);
        return pid == 0 || pid == Environment.ProcessId ? 0 : root;
    }

    internal static nint RootWindow(nint window) => GetAncestor(window, 2); // GA_ROOT

    internal static double ScaleAt(Point point) =>
        GetDpiForMonitor(MonitorFromPoint(new PixelPoint(point), 2), 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;

    internal static Rect WorkAreaAt(Point point)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromPoint(new PixelPoint(point), 2), ref info)) return Rect.Empty;
        return new Rect(info.Left, info.Top, info.Right - info.Left, info.Bottom - info.Top);
    }

    public void Dispose()
    {
        if (_onButton == null) return;
        _onButton = null;
        Buttons -= Forward;
        if (Buttons != null || _sink == null) return;
        RegisterRawInputDevices(new Device(Remove, 0), 1, (uint)Marshal.SizeOf<Device>());
        _sink.RemoveHook(OnMessage);
        _sink.Dispose();
        _sink = null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Device(uint flags, nint target)
    {
        public ushort UsagePage = 1, Usage = 2; // Generic Desktop / Mouse
        public uint Flags = flags;
        public nint Target = target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public uint Type, Size;
        public nint Device, WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MousePacket
    {
        public Header Header;
        public uint FlagsAndPadding;
        public ushort Buttons, ButtonData;
        public uint RawButtons;
        public int LastX, LastY;
        public uint Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelPoint(Point point)
    {
        public int X = (int)point.X, Y = (int)point.Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size, MonitorLeft, MonitorTop, MonitorRight, MonitorBottom;
        public int Left, Top, Right, Bottom, Flags;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterRawInputDevices(in Device device, uint count, uint size);
    [DllImport("user32.dll")] private static extern uint GetRawInputData(nint handle, uint command, out MousePacket input, ref uint size, uint header);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out PixelPoint point);
    [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(PixelPoint point);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(PixelPoint point, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
}
