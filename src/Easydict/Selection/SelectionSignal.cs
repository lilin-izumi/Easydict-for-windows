using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace Easydict.Selection;

// Only watch the source subtree during an unsuccessful read. UIA event registration
// and removal must share an MTA thread. A stalled provider must not stall polling.
internal sealed class SelectionSignal : IDisposable
{
    private static int _listening;
    private readonly TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _consumed;

    internal SelectionSignal(nint window)
    {
        if (Interlocked.CompareExchange(ref _listening, 1, 0) == 0)
            _ = Task.Run(() => Listen(window));
    }

    private void Listen(nint window)
    {
        try
        {
            if (_stop.Task.IsCompleted) return;
            var root = AutomationElement.FromHandle(window);
            var selection = TextPattern.TextSelectionChangedEvent;
            AutomationEventHandler handler = (_, _) => _changed.TrySetResult();
            Automation.AddAutomationEventHandler(selection, root, TreeScope.Subtree, handler);
            try { _stop.Task.Wait(1500); }
            finally { Automation.RemoveAutomationEventHandler(selection, root, handler); }
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or ElementNotAvailableException
            or ArgumentException or NotSupportedException or UnauthorizedAccessException) { }
        finally { Volatile.Write(ref _listening, 0); }
    }

    internal async Task<bool> WaitAsync(int milliseconds)
    {
        var delay = Task.Delay(milliseconds);
        if (_consumed || await Task.WhenAny(_changed.Task, delay) == delay)
        {
            await delay;
            return false;
        }
        _consumed = true;
        return true;
    }

    public void Dispose() => _stop.TrySetResult();
}
