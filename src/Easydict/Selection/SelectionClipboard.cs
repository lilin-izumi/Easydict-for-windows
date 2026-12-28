using System;
using System.Runtime.InteropServices;
using System.Threading;
using Easydict.UI;

namespace Easydict.Selection;

internal interface ISelectionClipboard : IDisposable
{
    uint Sequence { get; }
    uint Writer { get; }
    bool Open();
    void Close();
    bool Backup();
    SelectionRead Read();
    bool Restore();
}

// Keep the backup entirely in memory. Never clear the clipboard as a probe.
// Unsupported formats, including private application data, veto the copy.
internal sealed class SelectionClipboard(nint owner) : ISelectionClipboard
{
    private const ushort Unicode = 13;
    private nint _backup;
    public uint Sequence => TextActions.GetClipboardSequenceNumber();
    public uint Writer
    {
        get
        {
            nint writer = GetClipboardOwner();
            if (writer == 0) return 0;
            MouseInput.GetWindowThreadProcessId(writer, out uint pid);
            return pid == 0 ? uint.MaxValue : pid;
        }
    }

    internal static SelectionRead Capture(ISelectionClipboard clipboard, uint pid, Func<bool> current, Func<bool> send)
    {
        using var transaction = clipboard;
        if (!current()) return new(SelectionStatus.CopyBlocked);
        if (!clipboard.Open()) return new(SelectionStatus.ClipboardBusy);
        uint before;
        try
        {
            if (!clipboard.Backup()) return new(SelectionStatus.ClipboardUnsupported);
            before = clipboard.Sequence;
        }
        finally { clipboard.Close(); }
        if (!current()) return new(SelectionStatus.CopyBlocked);
        if (clipboard.Sequence != before) return new(SelectionStatus.ClipboardChanged);
        if (!send()) return new(SelectionStatus.CopyBlocked);

        // Complete restoration even if the user has dismissed the icon. Compare
        // and restore while holding the same exclusive lock to close the race.
        long start = Environment.TickCount64;
        uint observed = before;
        do
        {
            uint sequence = clipboard.Sequence;
            if (sequence != before)
            {
                if (observed == before) observed = sequence;
                if (clipboard.Open())
                {
                    try
                    {
                        // Some Win32 applications use OpenClipboard(NULL). Accept
                        // ownerless data only while the original target is still current.
                        uint writer = clipboard.Writer;
                        if (clipboard.Sequence != observed || (writer != 0 && writer != pid) ||
                            (writer == 0 && !current())) return new(SelectionStatus.ClipboardChanged);
                        SelectionRead result;
                        bool changed, restored;
                        try { result = current() ? clipboard.Read() : new(SelectionStatus.OutsideWindow); }
                        finally
                        {
                            changed = clipboard.Sequence != observed;
                            restored = !changed && clipboard.Restore();
                        }
                        if (changed) return new(SelectionStatus.ClipboardChanged);
                        if (!restored) return new(SelectionStatus.RestoreFailed);
                        if (!current()) return new(SelectionStatus.OutsideWindow);
                        return result.Text == null ? result : new(SelectionStatus.Found, result.Text, copied: true);
                    }
                    finally { clipboard.Close(); }
                }
            }
            Thread.Sleep(10);
        } while (Environment.TickCount64 - start < 350);
        return new(observed == before ? SelectionStatus.CopyFailed : SelectionStatus.ClipboardBusy);
    }

    public bool Open() => OpenClipboard(owner);
    public void Close() => CloseClipboard();

    public bool Backup()
    {
        if (CountClipboardFormats() == 0) return Marshal.GetLastWin32Error() == 0;
        // CF_TEXT, CF_OEMTEXT and CF_LOCALE are synthesized for plain Unicode text.
        uint format = 0;
        while ((format = EnumClipboardFormats(format)) != 0)
            if (format is not (1 or 7 or Unicode or 16)) return false;
        if (Marshal.GetLastWin32Error() != 0 || !IsClipboardFormatAvailable(Unicode)) return false;
        _backup = DuplicateText(GetClipboardData(Unicode));
        return _backup != 0;
    }

    // Preallocate the restore handle before the source can overwrite anything.
    internal static nint DuplicateText(nint data) =>
        data == 0 || GlobalSize(data) is 0 or > 2_097_152 ? 0 : OleDuplicateData(data, Unicode, 2 /* GMEM_MOVEABLE */);

    public SelectionRead Read() => IsClipboardFormatAvailable(Unicode)
        ? ReadText(GetClipboardData(Unicode)) : new(SelectionStatus.CopyFailed);

    internal static SelectionRead ReadText(nint data)
    {
        if (data == 0) return new(SelectionStatus.CopyFailed);
        int limit = (int)Math.Min(GlobalSize(data) / 2, SelectionReader.MaxLength + 1u);
        nint address = GlobalLock(data);
        if (address == 0) return new(SelectionStatus.CopyFailed);
        try
        {
            int length = 0;
            while (length < limit && Marshal.ReadInt16(address, length * 2) != 0) length++;
            if (length == limit) return new(SelectionStatus.TooLong);
            return SelectionReader.Clean(Marshal.PtrToStringUni(address, length));
        }
        finally { GlobalUnlock(data); }
    }

    public bool Restore()
    {
        if (!EmptyClipboard()) return false;
        if (_backup == 0) return true;
        if (SetClipboardData(Unicode, _backup) == 0) return false;
        _backup = 0; // Ownership transferred to Windows.
        return true;
    }

    public void Dispose()
    {
        if (_backup != 0) GlobalFree(_backup);
        _backup = 0;
    }

    [DllImport("user32.dll")] private static extern bool OpenClipboard(nint window);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern nint GetClipboardOwner();
    [DllImport("user32.dll", SetLastError = true)] private static extern int CountClipboardFormats();
    [DllImport("user32.dll", SetLastError = true)] private static extern uint EnumClipboardFormats(uint format);
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")] private static extern nint GetClipboardData(uint format);
    [DllImport("user32.dll")] private static extern nint SetClipboardData(uint format, nint data);
    [DllImport("user32.dll")] private static extern bool EmptyClipboard();
    [DllImport("ole32.dll")] private static extern nint OleDuplicateData(nint source, ushort format, uint flags);
    [DllImport("kernel32.dll")] private static extern nuint GlobalSize(nint data);
    [DllImport("kernel32.dll")] private static extern nint GlobalLock(nint data);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(nint data);
    [DllImport("kernel32.dll")] internal static extern nint GlobalFree(nint data);
}
