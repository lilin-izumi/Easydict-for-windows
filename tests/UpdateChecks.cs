using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Easydict.Preferences;
using Easydict.UI;
using Easydict.Updates;
using Velopack;
using Velopack.Locators;
using Velopack.Logging;
using Velopack.Sources;

namespace Easydict.Tests;

internal static class UpdateChecks
{
    internal static void Run(string[] args)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        var frame = new DispatcherFrame();
        var task = dispatcher.InvokeAsync(() => CheckAsync(args)).Task.Unwrap().WaitAsync(TimeSpan.FromSeconds(30));
        _ = task.ContinueWith(_ => dispatcher.InvokeAsync(() => frame.Continue = false), TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
        Console.WriteLine("Update checks, download, cancellation, verification and settings UI passed");
    }

    private static async Task CheckAsync(string[] args)
    {
        var temp = Directory.CreateTempSubdirectory("Easydict-Updates-");
        try
        {
            var source = new SampleSource();
            var locator = new TestVelopackLocator(ReleaseSource.PackageId, "0.9.0", temp.FullName);
            using var updates = new AppUpdater(source, locator);
            async Task OverlappingChecks(bool automatic)
            {
                source.ResumeCheck = new(TaskCreationOptions.RunContinuationsAsynchronously);
                var pending = updates.CheckAsync(automatic: true);
                var second = updates.CheckAsync(automatic);
                source.ResumeCheck.SetResult();
                await Task.WhenAll(pending, second);
                source.ResumeCheck = null;
            }
            int notices = 0;
            updates.NewVersion += _ => notices++;
            await updates.CheckAsync(automatic: true);
            if (source.Checks != 0) throw new Exception("Disabled automatic checks used the network");
            updates.SetAutomatic(true);
            await OverlappingChecks(automatic: true);
            if (source.Checks != 1 || source.Downloads != 0 || notices != 1 || updates.AvailableVersion != "0.10.0")
                throw new Exception("Version comparison, duplicate check or premature download");
            await updates.CheckAsync(automatic: true);
            if (notices != 1) throw new Exception("Repeated update notification");
            source.Version = "0.9.0";
            await updates.CheckAsync();
            if (updates.State != UpdateState.Current) throw new Exception("Offered current version");
            source.Version = "0.8.1";
            await updates.CheckAsync();
            if (updates.State != UpdateState.Current) throw new Exception("Offered downgrade");
            source.Version = "0.10.0-beta.1";
            await updates.CheckAsync();
            if (updates.State != UpdateState.CheckFailed) throw new Exception("Accepted prerelease");
            source.Version = "0.10.0";
            source.Failure = new TimeoutException();
            await OverlappingChecks(automatic: false);
            if (updates.State != UpdateState.CheckFailed || updates.CheckError != "检查更新超时")
                throw new Exception("Manual check did not receive the in-flight timeout");
            source.Failure = new HttpRequestException(null, null, HttpStatusCode.NotFound);
            await updates.CheckAsync();
            if (updates.CheckError != "未找到正式版更新信息") throw new Exception("Missing release shown as up to date");
            source.Failure = null;
            await updates.CheckAsync();
            CheckDialog(updates, args.Contains("--render"), "下载更新");

            source.Hold = true;
            var pending = updates.DownloadAsync();
            await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
            await updates.DownloadAsync();
            updates.CancelDownload();
            await pending;
            if (updates.State != UpdateState.Available || source.Downloads != 1)
                throw new Exception("Download cancellation or duplicate request failed");
            source.Hold = false;
            source.Corrupt = true;
            await updates.DownloadAsync();
            if (updates.State != UpdateState.DownloadFailed) throw new Exception("Accepted damaged download");
            source.Corrupt = false;
            File.WriteAllText(Path.Combine(temp.FullName, source.Name), "broken cache");
            await updates.DownloadAsync();
            if (source.Downloads != 3 || updates.State != UpdateState.Ready)
                throw new Exception("Did not replace a damaged cached package");
            CheckDialog(updates, args.Contains("--render"), "安装并重启");

            int at = Array.IndexOf(args, "--release");
            if (at >= 0) await VerifyRelease(new DirectoryInfo(args[at + 1]), temp.CreateSubdirectory("download"));
        }
        finally { temp.Delete(recursive: true); }
    }

    private static void CheckDialog(AppUpdater updates, bool render, string action)
    {
        var dialog = new SettingsWindow(new Settings(), _ => throw new Exception("Unexpected write"), updates);
        dialog.OpenUpdatesSheet();
        var root = dialog.Root;
        root.Measure(new Size(dialog.Width, dialog.Height));
        root.Arrange(new Rect(0, 0, dialog.Width, dialog.Height));
        root.UpdateLayout();
        if ((string)dialog.UpdateAction.Content != action || !dialog.UpdateStatus.Text.Contains("0.10.0") ||
            dialog.ReleasePage.Visibility != Visibility.Visible || dialog.UpdateAction.ActualWidth < 50 ||
            ((ScrollViewer)dialog.Tabs.Template.FindName("Pages", dialog.Tabs)).ScrollableHeight > 1)
            throw new Exception("Unusable update controls");
        if (render) SurfaceChecks.Capture(root, "Updates-" + updates.State);
        dialog.Close();
    }

    private static async Task VerifyRelease(DirectoryInfo release, DirectoryInfo download)
    {
        var feed = ReleaseSource.Parse(File.ReadAllText(Path.Combine(release.FullName, "releases.win.json")));
        var asset = feed.Assets.Single();
        var files = release.GetFiles();
        var setup = files.Single(f => f.Name.EndsWith("-Setup.exe"));
        var portable = files.Single(f => f.Name.EndsWith("-Portable.zip"));
        var markdown = File.ReadAllText(Path.Combine(release.Parent!.FullName, "release.md")).ReplaceLineEndings("\n");
        var summary = markdown.Split('\n', 2);
        if (files.Length != 4 || !summary[0].Contains($"/download/v{asset.Version}/{setup.Name}") ||
            !summary[0].Contains($"/download/v{asset.Version}/{portable.Name}")) throw new Exception("Incorrect release links");
        if ((summary.ElementAtOrDefault(1) ?? "").Trim() != (asset.NotesMarkdown ?? "").ReplaceLineEndings("\n").Trim())
            throw new Exception("GitHub and Velopack release notes differ");
        using (var zip = ZipFile.OpenRead(portable.FullName))
        {
            foreach (var item in new[] { ".portable", "Update.exe", "Easydict-for-windows.exe", "current/Easydict.exe",
                         "current/sq.version", "current/LICENSE", "current/docs/Velopack-LICENSE.txt" })
                if (zip.GetEntry(item) == null) throw new Exception("Missing portable file " + item);
        }
        using var installer = setup.OpenRead();
        installer.Seek(-asset.Size, SeekOrigin.End);
        if (Convert.ToHexString(await SHA256.HashDataAsync(installer)) != asset.SHA256)
            throw new Exception("Unexpected embedded installer package");
        var locator = new TestVelopackLocator(ReleaseSource.PackageId, "0.0.1", download.FullName);
        using var updates = new AppUpdater(new SimpleFileSource(release), locator);
        await updates.CheckAsync();
        await updates.DownloadAsync();
        if (updates.State != UpdateState.Ready || updates.UpdatePendingRestart?.Version != asset.Version)
            throw new Exception("Local Velopack package could not be staged");
        Console.WriteLine($"Four release assets and local Velopack upgrade to {asset.Version} verified");
    }

    private sealed class SampleSource : IUpdateSource
    {
        public string Version = "0.10.0";
        public string Name => $"{ReleaseSource.PackageId}-{Version}-full.nupkg";
        public int Checks, Downloads;
        public bool Hold, Corrupt;
        public Exception? Failure;
        public TaskCompletionSource? ResumeCheck;
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly byte[] _bytes = { 1, 2, 3 };

        public async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel,
            Guid? stagingId = null, VelopackAsset? latestLocalRelease = null)
        {
            Checks++;
            if (ResumeCheck != null) await ResumeCheck.Task;
            if (Failure != null) throw Failure;
            var asset = new { PackageId = ReleaseSource.PackageId, Version, Type = "Full", FileName = Name,
                SHA256 = Convert.ToHexString(SHA256.HashData(_bytes)), Size = _bytes.Length };
            return ReleaseSource.Parse(JsonSerializer.Serialize(new { Assets = new[] { asset } }));
        }

        public async Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile,
            Action<int> progress, CancellationToken cancelToken)
        {
            Downloads++;
            Started.TrySetResult();
            if (Hold) await Task.Delay(Timeout.Infinite, cancelToken);
            await File.WriteAllBytesAsync(localFile, Corrupt ? [0, 0, 0] : _bytes, cancelToken);
            progress(100);
        }
    }
}
