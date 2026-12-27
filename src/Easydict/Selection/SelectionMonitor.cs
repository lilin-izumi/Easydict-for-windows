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

/// <summary>Owned by the application dispatcher. No keyboard, clipboard or network access.</summary>
public sealed class SelectionMonitor : IDisposable
{
    private readonly Action<string> _onQuery;
    private readonly Func<Settings>? _getSettings;
    internal event Action? ExternalPressed;
    private readonly MouseInput _mouse;
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private SelectionIcon? _icon;
    private Press? _press;
    private Press? _previousClick;
    private Candidate? _candidate;
    private int _revision;
    private bool _disposed;

    private sealed record Press(nint Window, Point Origin, long Time, bool Repeated);
    private sealed record Candidate(Press Press, string Text, Rect Frame, double Scale);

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
        if (button == MouseInput.Button.Up)
        {
            if (_press is not { } press) return;
            _press = null;
            var dragged = SelectionRules.Dragged(press.Origin, point, MouseInput.ScaleAt(point));
            _previousClick = dragged ? null : press;
            if (dragged || press.Repeated) _ = InspectAsync(press, point, _revision);
            return;
        }

        _press = null;
        var previous = _previousClick;
        _previousClick = null;
        // Let the nonactivating icon receive its click before retiring this request.
        if (button == MouseInput.Button.Down && _candidate?.Frame.Contains(point) == true) return;
        Dismiss();
        if (button != MouseInput.Button.Down) return;
        var window = MouseInput.ExternalWindowAt(point);
        if (window == 0) return;
        ExternalPressed?.Invoke();
        var repeated = previous?.Window == window &&
            time - previous.Time <= MouseInput.DoubleClickTime &&
            !SelectionRules.Dragged(previous.Origin, point, MouseInput.ScaleAt(point));
        _press = new Press(window, point, time, repeated);
    }

    private async Task InspectAsync(Press press, Point release, int revision)
    {
        // Give the foreground control time to finish publishing its new range.
        await Task.Delay(press.Repeated ? 150 : 40);
        if (!IsCurrent(press, revision)) return;
        var text = await SelectionReader.ReadAsync(press.Window, press.Origin);
        if (text == null || !IsCurrent(press, revision)) return;

        var scale = MouseInput.ScaleAt(release);
        var frame = SelectionRules.Place(MouseInput.WorkAreaAt(release), release, scale);
        if (frame.IsEmpty || !SelectionRules.Near(frame, MouseInput.Cursor, scale)) return;
        if (_getSettings != null && !ShouldShowIcon(text, _getSettings())) return;
        _candidate = new Candidate(press, text, frame, scale);
        _icon ??= new SelectionIcon(() => _ = ActivateAsync());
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

    private bool IsCurrent(Press press, int revision) =>
        !_disposed && _revision == revision && MouseInput.Foreground == press.Window;

    private async Task ActivateAsync()
    {
        if (_candidate is not { } target) return;
        Dismiss();
        var revision = _revision;
        if (!IsCurrent(target.Press, revision)) return;
        // The selection can change without a mouse event, e.g. after typing.
        // Only release the exact text the user just chose, and only once.
        var current = await SelectionReader.ReadAsync(target.Press.Window, target.Press.Origin);
        if (current == target.Text && IsCurrent(target.Press, revision)) _onQuery(current);
    }

    private void CheckIcon(object? sender, EventArgs args)
    {
        if (_candidate is not { } target || MouseInput.Foreground != target.Press.Window ||
            !SelectionRules.Near(target.Frame, MouseInput.Cursor, target.Scale) ||
            Environment.TickCount64 - target.Press.Time > 15000)
            Dismiss();
    }

    internal void Dismiss()
    {
        _revision++;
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
