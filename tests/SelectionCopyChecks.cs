using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using Easydict.Preferences;
using Easydict.Selection;

namespace Easydict.Tests;

internal static class SelectionCopyChecks
{
    private const uint Source = 42;

    internal static void Run()
    {
        CheckNativeMemory();
        var disabled = new Settings();
        var shortcut = disabled with { CopyMode = SelectionCopyMode.Shortcut };
        var auto = shortcut with { CopyMode = SelectionCopyMode.Automatic, AutoCopyApps = "Book.exe, Reader.exe" };
        var pointer = new SelectionRequest(1, new Point(-50, 100), new Point(200, 100), SelectionGesture.Drag, 1.5);
        var key = pointer with { Gesture = SelectionGesture.Shortcut };
        var verify = pointer with { Gesture = SelectionGesture.Verify };
        Check(pointer.Touches(new Rect(-40, 100, 10, 12)));
        Check(pointer.Touches(new Rect(125, 100, 70, 12)));
        Check(!pointer.Touches(new Rect(50, 250, 20, 15)) && !pointer.Touches(Rect.Empty));
        Check(!SelectionWorkflow.MayCopy(key, disabled, SelectionStatus.NoPattern));
        Check(!SelectionWorkflow.MayCopy(pointer, shortcut, SelectionStatus.NoPattern));
        Check(SelectionWorkflow.MayCopy(key, shortcut, SelectionStatus.NoPattern));
        Check(SelectionWorkflow.MayCopy(pointer, auto, SelectionStatus.NoPattern));
        Check(!SelectionWorkflow.MayCopy(verify, auto, SelectionStatus.NoPattern));
        Check(SelectionWorkflow.MayCopy(verify with { VerifyCopy = true }, auto, SelectionStatus.NoPattern));
        foreach (SelectionStatus status in Enum.GetValues<SelectionStatus>())
            if (status != SelectionStatus.NoPattern)
                Check(!SelectionWorkflow.MayCopy(key, auto, status) && !SelectionWorkflow.MayCopy(pointer, auto, status));

        Check(!shortcut.AllowsAutoCopy("Reader.exe") && auto.AllowsAutoCopy("reader.EXE"));
        Check(!auto.AllowsAutoCopy("BadReader.exe") && !auto.AllowsAutoCopy("Book"));
        Check(!(auto with { SelectionEnabled = false }).AllowsAutoCopy("Book.exe"));
        Check(!(auto with { AutoCopyApps = "" }).AllowsAutoCopy("Book.exe"));
        Check(!Settings.ValidApplicationName("*.exe") && !Settings.ValidApplicationName(@"C:\Book.exe"));
        Check(SelectionCopy.IsCopyItem("&Copy\tCtrl+C") && SelectionCopy.IsCopyItem("复制(&C)\tCtrl+C"));
        Check(!SelectionCopy.IsCopyItem("Cut\tCtrl+C") && !SelectionCopy.IsCopyItem("Copy\tCtrl+Shift+C"));

        var board = new Board();
        bool current = true;
        SelectionRead Capture(Action? afterCopy = null)
        {
            var result = SelectionClipboard.Capture(board, Source, () => current, () =>
            {
                Check(!board.Locked);
                board.Copies++;
                board.Sequence++;
                afterCopy?.Invoke();
                return true;
            });
            Check(!board.Locked && board.Disposed);
            return result;
        }

        var text = Capture();
        Check(text.Text == "sample" && text.Copied && board.Restores == 1 && board.Copies == 1);
        board = new Board { Writer = 0 };
        Check(Capture().Text == "sample" && board.Restores == 1);
        board = new Board { Unsupported = true };
        Check(Capture().Status == SelectionStatus.ClipboardUnsupported && board.Copies == 0);
        board = new Board { Busy = true };
        Check(Capture().Status == SelectionStatus.ClipboardBusy && board.Copies == 0);
        board = new Board { Writer = Source + 1 };
        Check(Capture().Status == SelectionStatus.ClipboardChanged && board.Reads == 0 && board.Restores == 0);
        board = new Board { ChangedAtOpen = true };
        Check(Capture().Status == SelectionStatus.ClipboardChanged && board.Reads == 0 && board.Restores == 0);
        board = new Board { ChangedAtClose = true };
        Check(Capture().Status == SelectionStatus.ClipboardChanged && board.Copies == 0);
        board = new Board { ChangedDuringRead = true };
        Check(Capture().Status == SelectionStatus.ClipboardChanged && board.Restores == 0);
        board = new Board { FailedRestore = true };
        Check(Capture().Status == SelectionStatus.RestoreFailed && board.Restores == 1);
        board = new Board { FailedRead = true };
        try { Capture(); throw new Exception("Expected read failure"); }
        catch (InvalidOperationException) { Check(board.Restores == 1 && board.Disposed && !board.Locked); }
        board = new Board { Value = new string('a', 16385) };
        Check(Capture().Status == SelectionStatus.TooLong && board.Restores == 1);
        board = new Board { Value = "" };
        Check(Capture().Status == SelectionStatus.Empty && board.Restores == 1);
        board = new Board();
        Check(Capture(() => current = false).Status == SelectionStatus.OutsideWindow && board.Restores == 1);
        board = new Board();
        Check(Capture().Status == SelectionStatus.CopyBlocked && board.Copies == 0);
        board = new Board();
        Check(SelectionClipboard.Capture(board, Source, () => true, () => true).Status == SelectionStatus.CopyFailed);
        Check(board.Reads == 0 && board.Restores == 0 && board.Disposed);
        Console.WriteLine("Selection fallback policy, clipboard isolation, cancellation and restore passed");
    }

    // Exercise the actual Win32 movable handles without opening the user's clipboard.
    private static void CheckNativeMemory()
    {
        foreach (var sample in new[] { "  中文\r\n\uFFFC📖  ", "", new string('a', 16384), new string('a', 16385) })
        {
            nint original = Marshal.StringToHGlobalUni(sample);
            nint duplicate;
            try { duplicate = SelectionClipboard.DuplicateText(original); }
            finally { Marshal.FreeHGlobal(original); }
            Check(duplicate != 0);
            try
            {
                var read = SelectionClipboard.ReadText(duplicate);
                var expected = SelectionReader.Clean(sample);
                Check(read.Text == expected.Text && read.Status == expected.Status);
            }
            finally { SelectionClipboard.GlobalFree(duplicate); }
        }
    }

    private sealed class Board : ISelectionClipboard
    {
        public uint Sequence { get; set; } = 1;
        public uint Writer { get; init; } = Source;
        internal bool Unsupported, Busy, FailedRestore, FailedRead, ChangedAtOpen, ChangedAtClose, ChangedDuringRead, Locked, Disposed;
        internal int Copies, Reads, Restores;
        internal string Value = "sample";

        public bool Open()
        {
            Check(!Locked && !Disposed);
            if (ChangedAtOpen && Copies > 0) Sequence++;
            return Locked = !Busy;
        }

        public void Close()
        {
            Check(Locked);
            Locked = false;
            if (ChangedAtClose) Sequence++;
        }

        public bool Backup() { Check(Locked); return !Unsupported; }

        public SelectionRead Read()
        {
            Check(Locked);
            Reads++;
            if (FailedRead) throw new InvalidOperationException();
            if (ChangedDuringRead) Sequence++;
            return SelectionReader.Clean(Value);
        }

        public bool Restore() { Check(Locked); Restores++; return !FailedRestore; }
        public void Dispose() => Disposed = true;
    }

    private static void Check(bool value, [CallerLineNumber] int line = 0)
    {
        if (!value) throw new Exception($"Selection copy test failed at line {line}");
    }
}
