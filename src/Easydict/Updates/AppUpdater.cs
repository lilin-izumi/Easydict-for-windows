using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Velopack;
using Velopack.Exceptions;
using Velopack.Locators;
using Velopack.Sources;

namespace Easydict.Updates;

internal enum UpdateState { Idle, Checking, Current, Available, Downloading, Ready, CheckFailed, DownloadFailed }

// The tray and General tab share a single operation. Only a user action can start a download or apply it.
internal sealed class AppUpdater : UpdateManager, IDisposable
{
    private readonly DispatcherTimer _timer = new();
    private readonly string? _stamp;
    private UpdateInfo? _update;
    private CancellationTokenSource? _download;
    private bool _manualCheck;
    private bool _disposed;

    internal AppUpdater(IUpdateSource? source = null, IVelopackLocator? locator = null)
        : base(source ?? new ReleaseSource(), locator: locator)
    {
        if (IsInstalled && Locator.PackagesDir is { } packages)
            _stamp = Path.Combine(packages, ".last-check");
        _timer.Tick += async (_, _) => await CheckAsync(automatic: true);
    }

    internal string VersionText => CurrentVersion?.ToString() ?? typeof(App).Assembly.GetName().Version!.ToString(3);
    internal string? AvailableVersion => _update?.TargetFullRelease.Version.ToString();
    internal UpdateState State { get; private set; }
    internal string CheckError { get; private set; } = "";
    internal int Percent { get; private set; }
    internal event Action? Changed;
    internal event Action<string>? NewVersion;

    internal void SetAutomatic(bool enabled)
    {
        _timer.Stop();
        if (!enabled || _stamp == null || _disposed) return;
        var delay = TimeSpan.FromSeconds(30);
        try
        {
            var remaining = File.GetLastWriteTimeUtc(_stamp) - DateTime.UtcNow + TimeSpan.FromDays(1);
            if (remaining > delay && remaining <= TimeSpan.FromDays(1)) delay = remaining;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        _timer.Interval = delay;
        _timer.Start();
    }

    internal async Task CheckAsync(bool automatic = false)
    {
        if (_disposed || (automatic && !_timer.IsEnabled)) return;
        if (_timer.IsEnabled) _timer.Interval = TimeSpan.FromDays(1);
        if (State == UpdateState.Checking)
        {
            if (!automatic) _manualCheck = true;
            return;
        }
        if (State is UpdateState.Downloading or UpdateState.Ready) return;
        _manualCheck = !automatic;
        var previous = State;
        SetState(UpdateState.Checking);
        string? last = AvailableVersion;
        if (_stamp != null)
        {
            try
            {
                if (File.Exists(_stamp)) last = File.ReadAllText(_stamp);
                File.WriteAllText(_stamp, last ?? "");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        try
        {
            var update = await Task.Run(async () =>
            {
                if (IsInstalled) return await CheckForUpdatesAsync();
                // An unpackaged development build can check, but cannot self-replace.
                var feed = await Source.GetReleaseFeed(Log, ReleaseSource.PackageId, "win");
                var asset = feed.Assets[0];
                return asset.Version > SemanticVersion.Parse(VersionText) ? new UpdateInfo(asset, false) : null;
            });
            if (_disposed || (!_manualCheck && !_timer.IsEnabled)) { SetState(previous); return; }
            _update = update;
        }
        catch (Exception error)
        {
            if (!_manualCheck) { SetState(previous); return; }
            CheckError = error switch
            {
                HttpRequestException { StatusCode: HttpStatusCode.NotFound } => "未找到正式版更新信息",
                OperationCanceledException or TimeoutException => "检查更新超时",
                _ => "无法检查更新"
            };
            SetState(UpdateState.CheckFailed);
            return;
        }
        SetState(_update == null ? UpdateState.Current : UpdateState.Available);
        if (AvailableVersion is { } version && last != version)
        {
            if (_stamp != null)
            {
                try { File.WriteAllText(_stamp, version); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (!_manualCheck) NewVersion?.Invoke(version);
        }
    }

    internal async Task DownloadAsync()
    {
        if (_disposed || !IsInstalled || _update == null ||
            State is not (UpdateState.Available or UpdateState.DownloadFailed)) return;
        using var download = new CancellationTokenSource();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(download.Token);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        _download = download;
        Percent = 0;
        SetState(UpdateState.Downloading);
        IProgress<int> progress = new Progress<int>(value =>
        {
            if (_disposed || _download != download) return;
            Percent = value;
            Changed?.Invoke();
        });
        var update = _update;
        try
        {
            await Task.Run(async () =>
            {
                var asset = update.TargetFullRelease;
                // Velopack skips verification when a previous session already downloaded this file.
                string cached = Path.Combine(Locator.PackagesDir!, Path.GetFileName(asset.FileName));
                if (File.Exists(cached))
                {
                    try { await VerifyPackageChecksumAsync(asset); }
                    catch (ChecksumFailedException) { File.Delete(cached); }
                }
                timeout.Token.ThrowIfCancellationRequested();
                await DownloadUpdatesAsync(update, progress.Report, timeout.Token);
            });
            SetState(UpdateState.Ready);
        }
        catch (OperationCanceledException) when (download.IsCancellationRequested) { SetState(UpdateState.Available); }
        catch { SetState(UpdateState.DownloadFailed); }
        finally { _download = null; }
    }

    internal void CancelDownload() => _download?.Cancel();

    internal void InstallOnExit()
    {
        if (State != UpdateState.Ready || _update == null) throw new InvalidOperationException();
        WaitExitThenApplyUpdates(_update.TargetFullRelease, restart: true);
    }

    private void SetState(UpdateState state)
    {
        State = state;
        if (!_disposed) Changed?.Invoke();
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        CancelDownload();
    }
}
