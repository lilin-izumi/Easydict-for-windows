using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace Easydict.Updates;

// Only the public release marked Latest is eligible. Fetch its index without
// sending the local version, a staging ID, or any translation service headers.
internal sealed class ReleaseSource : IUpdateSource
{
    internal const string Releases = "https://github.com/lilin-izumi/Easydict-for-windows/releases";
    internal const string PackageId = "Easydict.Windows";
    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(10),
        MaxResponseContentBufferSize = 1024 * 1024
    };

    public async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel,
        Guid? stagingId = null, VelopackAsset? latestLocalRelease = null)
    {
        string json = await Client.GetStringAsync(Releases + "/latest/download/releases.win.json").ConfigureAwait(false);
        return Parse(json);
    }

    internal static VelopackAssetFeed Parse(string json)
    {
        var feed = VelopackAssetFeed.FromJson(json);
        if (feed.Assets is not [{ Type: VelopackAssetType.Full, PackageId: PackageId,
                Version: { IsPrerelease: false }, Size: > 0, SHA256.Length: 64 } asset] ||
            asset.FileName != $"{PackageId}-{asset.Version}-full.nupkg" ||
            !Version.TryParse(asset.Version.ToString(), out var version) || version.Build < 0 || version.Revision != -1 ||
            asset.SHA256.AsSpan().ContainsAnyExcept("0123456789ABCDEF"))
            throw new InvalidDataException("更新索引与 Windows 正式版不匹配");
        return feed;
    }

    // Pin the download to the version the user saw, even if another release goes live.
    public Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile,
        Action<int> progress, CancellationToken cancelToken)
    {
        string url = $"{Releases}/download/v{releaseEntry.Version}/{releaseEntry.FileName}";
        return new HttpClientFileDownloader().DownloadFile(url, localFile, progress, null, 10, cancelToken);
    }
}
