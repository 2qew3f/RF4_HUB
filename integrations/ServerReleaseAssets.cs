using System.Text.RegularExpressions;

namespace Rf4Hub;

public sealed partial class Vault
{
    private async Task<byte[]> ReleaseMetadata(string url, int limit, CancellationToken token)
    {
        using var result = await ServerFeed.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        result.EnsureSuccessStatusCode();
        Require(result.RequestMessage?.RequestUri is not Uri final || GitHubSource.SafeRedirect(final), Contracts.Error);
        Require(result.Content.Headers.ContentLength is not long size || size <= limit, "发布记录超过上限。");
        await result.Content.LoadIntoBufferAsync(limit, token);
        return await result.Content.ReadAsByteArrayAsync(token);
    }

    // GitHub serves these public assets independently of the REST API quota.
    // Derive all URLs from validated identities, never from release notes or HTML.
    private async Task<List<ServerRelease>> LatestServerAssets(string url, string mirror, CancellationToken token)
    {
        var bytes = await ReleaseMetadata(url, 65536, token);
        using var doc = Contracts.Parse(bytes);
        var data = doc.RootElement;
        var tag = data.GetProperty("version").GetString() ?? "";
        Require(ValidServerTag(tag, false) && data.GetProperty("channel").GetString() == "stable", Contracts.Error);
        var host = Contracts.Host(data);
        var name = $"RF4SS-Core-{tag}-game-{host.GameVersion}-{host.Commit}.zip";
        var official = $"https://github.com/{Repo}/releases/download/{tag}/{name}";
        string Source(string link) => GitHubSource.Mirror(mirror, link) ?? link;
        async Task<long> Size()
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, Source(official));
            using var reply = await ServerFeed.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            reply.EnsureSuccessStatusCode();
            Require(reply.RequestMessage?.RequestUri is not Uri final || GitHubSource.SafeRedirect(final), Contracts.Error);
            var size = reply.Content.Headers.ContentLength ?? 0;
            Require(size is > 0 and <= 512L << 20, Contracts.Error);
            return size;
        }
        var digest = ReleaseMetadata(Source(official + ".sha256"), 512, token);
        var length = Size();
        await Task.WhenAll(digest, length);
        var match = Regex.Match(Encoding.UTF8.GetString(await digest), @"\A([a-f0-9]{64})  " + Regex.Escape(name) + @"\r?\n?\z");
        Require(match.Success, Contracts.Error);
        var release = new ServerRelease(tag, host.GameVersion, name, await length, match.Groups[1].Value,
            CoreCommit: host.Commit, Host: host);
        var known = State.Releases.ToList();
        var old = known.Find(x => x.Tag == tag);
        if (old != null)
        {
            Require(old.GameVersion == host.GameVersion && (old.Host == null || old.Host == host) &&
                (old.Manifest == null || old.Manifest.Bytes == bytes.Length &&
                    old.Manifest.Sha256 == Convert.ToHexStringLower(SHA256.HashData(bytes))) &&
                (old.CoreCommit == null || old.Name == name && old.CoreCommit == host.Commit &&
                    old.Bytes == release.Bytes && old.Sha256 == release.Sha256),
                "已知发布包的摘要发生变化，保留旧版本，请查看上游发布记录。");
            release = release with { Manifest = old.Manifest, AssetId = old.CoreCommit == null ? 0 : old.AssetId,
                Standalone = old.CoreCommit == null ? new(old.Name, old.Bytes, old.Sha256) : old.Standalone };
            known.Remove(old);
        }
        known.Add(release);
        return known;
    }
}
