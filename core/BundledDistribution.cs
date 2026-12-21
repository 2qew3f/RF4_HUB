using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Rf4Hub;

public sealed partial class Vault
{
    internal ServerRelease? BundleServer { get; private set; }
    internal BuildRevision? BundleRevision { get; private set; }
    internal string? BundleError { get; private set; }
    private const string BrokenDistribution = "整合包文件不完整或版本不匹配，请重新完整解压到新目录。";

    // Read only the distribution identity here. Actual installation still goes
    // through the ordinary local-only planner and verifies every component again.
    private void RegisterBundledDistribution()
    {
        var path = Combine(GetDirectoryName(BundleFolder)!, "rf4ss-distribution.json");
        if (!File.Exists(path)) return;
        try
        {
            Disk.NoLinks(path);
            var data = Disk.Read<JsonElement>(path, 64 << 10);
            var flavor = data.GetProperty("flavor").GetString();
            var channel = data.GetProperty("channel").GetString();
            var preview = channel == "preview";
            Require(data.GetProperty("schema").GetInt32() == 1 &&
                data.GetProperty("component").GetString() == "rf4ss-distribution" &&
                flavor is "hub" or "hub-mod" && channel is "stable" or "preview" &&
                data.GetProperty("gameVersion").GetString() == GameVersion, BrokenDistribution);
            var hub = data.GetProperty("hub");
            var hubTag = hub.GetProperty("tag").GetString() ?? "";
            var hubName = hub.GetProperty("name").GetString();
            Require(Regex.IsMatch(hubTag, preview ? @"\Apreview-[0-9a-f]{12}\z" : @"\Av[0-9]+\.[0-9]+\.[0-9]+\z") &&
                (hubName == $"RF4-Hub-{hubTag}-win-x64.zip" || !preview && hubName == $"RF4-Hub-Desktop-{hubTag}-win-x64.zip") &&
                ServerResources.Digest(hub.GetProperty("sha256").GetString()) && hub.GetProperty("bytes").GetInt64() > 0,
                BrokenDistribution);
            var server = ReadBundleServer(data.GetProperty("server"), preview);
            var existing = State.Releases.SingleOrDefault(x => x.Tag == server.Tag);
            Require(existing == null || existing.GameVersion == server.GameVersion &&
                existing.Name == server.Name && existing.Sha256 == server.Sha256 && existing.Bytes == server.Bytes &&
                existing.CoreCommit == server.CoreCommit && (existing.Host == null || existing.Host == server.Host),
                BrokenDistribution);
            BuildRevision? revision = null;
            if (flavor == "hub-mod")
            {
                revision = ReadBundleRevision(data, server, preview);
                var previous = State.Revisions.FirstOrDefault(r => r.Release?.Tag == revision.Release!.Tag);
                Require(previous == null || previous with { Date = revision.Date, Title = revision.Title,
                    Release = previous.Release! with { Archived = false } } == revision, BrokenDistribution);
            }
            else Require(!data.TryGetProperty("ofcm", out _) && !data.TryGetProperty("interopSource", out _),
                BrokenDistribution);

            // No catalog mutations until all identities, including previously
            // recorded tags, agree. Never replace a player's installed world.
            if (existing == null) State.Releases.Insert(0, server);
            else State.Releases[State.Releases.IndexOf(existing)] = server = existing with { Host = server.Host };
            if (revision != null)
            {
                State.Revisions.RemoveAll(r => r.Release?.Tag == revision.Release!.Tag);
                State.Revisions.Insert(0, revision);
            }
            BundleServer = server;
            BundleRevision = revision;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or
            JsonException or HubError or KeyNotFoundException or InvalidOperationException or ArgumentException or
            FormatException or OverflowException or NotSupportedException)
        {
            // Existing games remain accessible, but quick setup must not silently
            // replace a broken local distribution with a network download.
            BundleError = BrokenDistribution;
        }
    }

    private ServerRelease ReadBundleServer(JsonElement row, bool preview)
    {
        var tag = row.GetProperty("tag").GetString() ?? "";
        var commit = row.GetProperty("commit").GetString() ?? "";
        var name = row.GetProperty("name").GetString() ?? "";
        var sha = row.GetProperty("sha256").GetString() ?? "";
        var size = row.GetProperty("bytes").GetInt64();
        Require(ValidServerTag(tag, preview) && HashId(commit) && ServerResources.Digest(sha) &&
            name == $"RF4SS-Core-{tag}-game-{GameVersion}-{commit}.zip" && size is > 0 and <= 512L << 20,
            BrokenDistribution);
        var path = Disk.Child(BundleFolder, name);
        Disk.NoLinks(path);
        using var input = File.OpenRead(path);
        Require(input.Length == size && Convert.ToHexStringLower(SHA256.HashData(input)) == sha, BrokenDistribution);
        input.Position = 0;
        using var zip = new ZipArchive(input, ZipArchiveMode.Read);
        Require(zip.Entries.Count == ServerManifest.CoreFiles.Length + 1, BrokenDistribution);
        var build = zip.Entries.Single(e => e.FullName == "rf4ss-build.json");
        Require(build.Length is > 0 and <= 16384, BrokenDistribution);
        using var stream = build.Open();
        var bytes = new byte[build.Length];
        stream.ReadExactly(bytes);
        using var doc = Contracts.Parse(bytes);
        var release = new ServerRelease(tag, GameVersion, name, size, sha, CoreCommit:commit);
        return release with { Host = Contracts.ReleaseHost(doc.RootElement, release, embedded:true) };
    }

    private BuildRevision ReadBundleRevision(JsonElement data, ServerRelease server, bool preview)
    {
        var row = data.GetProperty("ofcm");
        var release = OfcmRelease.Parse(row, out var commit);
        Require(release is { Manifest:not null, Server:not null, Interop:not null } &&
            release.Preview == preview, BrokenDistribution);
        var source = data.GetProperty("interopSource");
        Require(source.GetProperty("tag").GetString() == "interop-" + GameVersion &&
            source.GetProperty("name").GetString() == $"OFCM-Interop-{GameVersion}-win-x64.zip" &&
            OfcmRelease.ReadAsset(source) is {} original && original.Sha256 == release.Interop.Sha256 &&
            original.Bytes == release.Interop.Bytes, BrokenDistribution);
        var path = Disk.Child(BundleFolder, "ofcm/" + OfcmRelease.Contract);
        Disk.NoLinks(path);
        Require(new FileInfo(path).Length == release.Manifest.Bytes, BrokenDistribution);
        var bytes = File.ReadAllBytes(path);
        Require(Convert.ToHexStringLower(SHA256.HashData(bytes)) == release.Manifest.Sha256, BrokenDistribution);
        using var doc = Contracts.Parse(bytes);
        var date = row.GetProperty("published_at").GetDateTimeOffset().ToString("O");
        var revision = PublishedRevision(commit, date, release.Tag, release, doc.RootElement);
        Require(BuildCatalog.ResourcesMatch(revision, server.Tag, GameVersion, server.Host), BrokenDistribution);
        foreach (var (name, file) in BundleFiles(release))
        {
            var asset = Disk.Child(BundleFolder, "ofcm/" + name);
            Disk.NoLinks(asset);
            Require(new FileInfo(asset).Length == file.Bytes, BrokenDistribution);
        }
        return revision;
    }

    internal static IEnumerable<(string Name, OfcmFile File)> BundleFiles(OfcmRelease release)
    {
        yield return (OfcmRelease.Player, release.Client);
        yield return (OfcmRelease.ServerBinary, release.Server!);
        yield return (OfcmRelease.InteropName, release.Interop!);
    }
}
