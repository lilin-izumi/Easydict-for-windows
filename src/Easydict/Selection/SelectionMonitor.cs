// Windows port of tisfeng/Easydict 2.31.0 (GPL-3.0), © 2025–2026 izual.
// Feature/Selection/{AutoSelection,EventMonitor,PopButtonController}.swift
// View/Query/Window/QuerySelection.swift
using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Easydict.Preferences;

namespace Easydict.Selection;

/// <summary>Owns gesture and icon state on the application dispatcher.</summary>
public sealed class SelectionMonitor : IDisposable
{
    private readonly Action<string> _onQuery;
    private readonly Func<Settings>? _getSettings;
    internal event Action? ExternalPressed;
    internal Func<Point, nint> WindowAt { get; init; } = MouseInput.ExternalWindowAt;
    internal Func<nint> Foreground { get; init; } = static () => MouseInput.Foreground;
    internal Func<Point> Cursor { get; init; } = static () => MouseInput.Cursor;
    internal Func<SelectionRequest, Settings, Func<bool>, Task<SelectionRead>> Read { get; init; } = SelectionWorkflow.ReadAsync;
    internal Func<bool> CanInspect { get; init; } = static () => true;
    private readonly MouseInput _mouse;
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private SelectionIcon? _icon;
    private Press? _press;
    private Press? _previousClick;
    private Candidate? _candidate;
    private volatile int _revision;
    private bool _disposed;

    private sealed record Press(nint Window, Point Origin, long Time, bool Repeated, bool Shift, bool Scrolled = false);
    private sealed record Candidate(SelectionRequest Request, string Text, Rect Frame, long ShownAt);

    public SelectionMonitor(Action<string> onQuery, Func<Settings>? getSettings = null)
    {
        _onQuery = onQuery ?? throw new ArgumentNullException(nameof(onQuery));
        _getSettings = getSettings;
        _mouse = new MouseInput(HandleButton);
        _watch.Tick += CheckIcon;
    }

    private void HandleButton(MouseInput.Button button, Point point, long time)
    {
        if (_disposed) return;
        if (button == MouseInput.Button.Wheel && _press is { } held)
        {
            // Scrolling can move the selection even when the pointer stays still.
            if (!held.Scrolled) _press = held with { Scrolled = true };
            return;
        }
        if (button == MouseInput.Button.Up)
        {
            if (_press is not { } press) return;
            _press = null;
            var dragged = press.Scrolled || SelectionRules.Dragged(press.Origin, point, MouseInput.ScaleAt(point));
            _previousClick = dragged ? null : press;
            if (dragged || press.Repeated || press.Shift) _ = InspectAsync(press, point, _revision);
            else if (point != press.Origin)
                SelectionDiagnostics.Report(SelectionGesture.Drag, SelectionStatus.ShortDrag, press.Time);
            return;
        }

        _press = null;
        var previous = _previousClick;
        _previousClick = null;
        // Route the press once. A WPF click handler could hide the icon before this
        // queued raw input arrives, making the same press look like an outside click.
        bool primary = button is MouseInput.Button.Down or MouseInput.Button.ShiftDown;
        if (primary && _icon?.IsAt(point) == true)
        {
            _ = ActivateAsync();
            return;
        }
        Dismiss();
        if (!primary || !CanInspect()) return;
        var window = WindowAt(point);
        if (window == 0) return;
        ExternalPressed?.Invoke();
        var repeated = previous?.Window == window &&
            time - previous.Time <= MouseInput.DoubleClickTime &&
            !SelectionRules.Dragged(previous.Origin, point, MouseInput.ScaleAt(point));
        _press = new Press(window, point, time, repeated, button == MouseInput.Button.ShiftDown);
    }

    private async Task InspectAsync(Press press, Point release, int revision)
    {
        // After scrolling, the original coordinates may refer to a different control.
        var anchor = press.Scrolled ? release : press.Origin;
        var gesture = press.Repeated ? SelectionGesture.Repeated :
            press.Shift ? SelectionGesture.Shift : SelectionGesture.Drag;
        long started = Environment.TickCount64;
        var scale = MouseInput.ScaleAt(release);
        var area = MouseInput.WorkAreaAt(release);
        var frame = SelectionRules.Place(area, release, scale);
        if (frame.IsEmpty) return;
        var request = new SelectionRequest(press.Window, anchor, release, gesture, scale);
        var settings = _getSettings?.Invoke() ?? new Settings();
        var result = await Read(request, settings,
            () => IsCurrent(press.Window, revision) && SelectionRules.Near(frame, Cursor(), scale));
        if (_revision != revision || !CanInspect()) return;
        void Report(SelectionStatus status) => SelectionDiagnostics.Report(gesture, status, started, result.Copied);
        if (!IsCurrent(press.Window, revision)) { Report(SelectionStatus.OutsideWindow); return; }
        var cursor = Cursor();
        if (!SelectionRules.Near(frame, cursor, scale)) { Report(SelectionStatus.Moved); return; }
        if (result.Status != SelectionStatus.Found || result.Text is not { } text) { Report(result.Status); return; }
        if (!ShouldShowIcon(text, settings)) { Report(SelectionStatus.Filtered); return; }
        // A retry may finish after the pointer has reached the intended badge.
        // Keep it visible without generating a MouseEnter on show.
        if (frame.Contains(cursor)) frame = SelectionRules.Place(area, cursor, scale);
        if (frame.IsEmpty) return;
        Report(SelectionStatus.Found);
        _candidate = new Candidate(request with { VerifyCopy = result.Copied }, text, frame, Environment.TickCount64);
        _icon ??= new SelectionIcon(() =>
        {
            if (_getSettings?.Invoke().ClickQuery != true) _ = ActivateAsync();
        });
        _watch.Start();
        _icon.ShowAt(frame);
    }

    // PopButtonController.shouldShowAutoQueryIcon applies only to automatic selections.
    internal static bool ShouldShowIcon(string text, Settings settings)
    {
        var remaining = text.AsSpan().Trim();
        if (!settings.SelectionEnabled || remaining.Length < settings.MinSelectionLength) return false;

        // Match Swift String.count, stopping as soon as the required grapheme exists.
        for (int i = 1; i < settings.MinSelectionLength; i++)
        {
            remaining = remaining[StringInfo.GetNextTextElementLength(remaining)..];
            if (remaining.IsEmpty) return false;
        }

        if (!settings.ExcludeChinese && !settings.ExcludeEnglish) return true;
        var (source, _) = UI.Languages.Resolve(text, null, null, false);
        return source == "zh-CN" ? !settings.ExcludeChinese : !settings.ExcludeEnglish;
    }

    private bool IsCurrent(nint window, int revision) =>
        !_disposed && _revision == revision && Foreground() == window;

    private async Task ActivateAsync()
    {
        if (_candidate is not { } target) return;
        Dismiss();
        var revision = _revision;
        var request = target.Request with { Gesture = SelectionGesture.Verify };
        if (!IsCurrent(request.Window, revision) || !CanInspect()) return;
        // The selection can change without a mouse event, e.g. after typing.
        // Only release the exact text the user just chose, and only once.
        long started = Environment.TickCount64;
        var result = await Read(request, _getSettings?.Invoke() ?? new Settings(),
            () => IsCurrent(request.Window, revision));
        if (!IsCurrent(request.Window, revision) || !CanInspect()) return;
        var status = result.Text != null && result.Text != target.Text ? SelectionStatus.Changed : result.Status;
        SelectionDiagnostics.Report(request.Gesture, status, started, result.Copied);
        if (status == SelectionStatus.Found && result.Text == target.Text) _onQuery(result.Text);
    }

    private void CheckIcon(object? sender, EventArgs args)
    {
        if (_candidate is not { } target || Foreground() != target.Request.Window ||
            !SelectionRules.Near(target.Frame, Cursor(), target.Request.Scale) ||
            Environment.TickCount64 - target.ShownAt > 15000)
            Dismiss();
    }

    internal void Dismiss()
    {
        _revision++;
        _press = null;
        _candidate = null;
        _watch.Stop();
        if (_icon?.IsVisible == true) _icon.Hide();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _mouse.Dispose();
        Dismiss();
        _watch.Tick -= CheckIcon;
        _icon?.Close();
    }
}
