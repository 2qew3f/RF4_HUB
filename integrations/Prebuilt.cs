using System.IO.Compression;

namespace Rf4Hub;

public sealed partial class Vault
{
    internal static readonly string[] BinaryFiles = [
        "LICENSE-OFCM", "LICENSE-RF4SS", "bin/admin.exe", "bin/gameserver.exe", "bin/gateway.exe", "bin/seed.exe"
    ];

    internal static void CheckServerInventory(JsonElement manifest)
    {
        var entries = manifest.GetProperty("files");
        Require(entries.ValueKind == JsonValueKind.Object && entries.EnumerateObject().Count() == BinaryFiles.Length &&
            BinaryFiles.All(name => entries.TryGetProperty(name, out var hash) && ServerResources.Digest(hash.GetString())),
            Contracts.Error);
    }

    private static bool MatchesPair(Package p, BuildRevision r) => p.Kind == "enhanced" && p.GameVersion == r.Game &&
        p.Source == r.Commit && p.Version == r.ServerVersion && p.ServerApi == r.Api && p.Host == r.Host &&
        p.Pair is {} pair && pair.Simulator == r.Simulator && pair.Overlay == r.Commit &&
        pair.ServerSha256 == r.Release?.Server?.Sha256 && pair.ManifestSha256 == r.Release?.Manifest?.Sha256 &&
        (pair.ResourceTag == r.Stock || ValidServerTag(pair.ResourceTag, PreviewTag(pair.ResourceTag))) &&
        ServerResources.Digest(pair.ResourceDigest);

    private bool KnownPair(Package package, string? stock = null) => package.Pair != null &&
        State.Revisions.Any(r => Supported(r) && (stock == null || r.Stock == stock) && MatchesPair(package, r));

    // A pre-contract stable archive may only supply resources for its named baseline.
    // It never proves Host API support. Rehash both resources before installing.
    private static bool ResourcesMatch(BuildRevision r, string tag, string game, HostContract? host)
    {
        if (game != r.Game) return false;
        if (r.Release?.Server == null) return tag == r.Stock;
        if (host == null) return tag == r.Stock;
        return r.Compatibility?.Matches(host) == true && host.Resources != null && host.Resources == r.Host?.Resources;
    }

    private Package? FindStock(BuildRevision r, string tag) => State.Packages.FirstOrDefault(p =>
        p.Kind == "server" && p.Version == tag && ResourcesMatch(r, tag, p.GameVersion, p.Host) &&
        (r.Release?.Server == null || p.Host != null || p.Source is "OpenFisherCommunity" or "offline" ||
         p.Source.StartsWith("core:", StringComparison.Ordinal)));

    internal IEnumerable<string> ResourceTags(BuildRevision r)
    {
        if (r.Release?.Server == null) return [r.Stock];
        var installed = State.Packages.Where(p => p.Kind == "server" && p.GameVersion == r.Game)
            .Select(p => p.Version).Where(tag => FindStock(r, tag) != null);
        var available = State.Releases.Where(x => ResourcesMatch(r, x.Tag, x.GameVersion, x.Host)).Select(x => x.Tag);
        var cached = State.Packages.Where(p => MatchesPair(p, r)).Select(p => p.Pair!.ResourceTag);
        return installed.Concat(available).Concat(cached).Distinct(StringComparer.Ordinal);
    }

    private string ResourceTag(BuildRevision r, string? requested)
    {
        var tags = ResourceTags(r);
        if (!string.IsNullOrEmpty(requested))
        {
            Require(tags.Contains(requested), "找不到匹配的增强版本，请重新选择。");
            return requested;
        }
        return tags.OrderByDescending(tag => r.Release?.Tag == BundleRevision?.Release?.Tag && tag == BundleServer?.Tag)
            .ThenBy(tag => FindStock(r, tag) == null)
            .ThenBy(tag => PreviewTag(tag))
            .ThenBy(tag => tag != r.Stock)
            .ThenByDescending(tag => Version.TryParse(tag[1..], out var v) ? v : null)
            .ThenByDescending(tag => tag, StringComparer.Ordinal)
            .FirstOrDefault() ?? throw new HubError("缺少匹配的纯净版服务端，请刷新版本或导入完整包。");
    }

    private async Task<Package> InstallPrebuilt(Package stock, BuildRevision selected, Stage stage, Work work)
    {
        var release = selected.Release!;
        Require(Supported(selected) && release is { Server: not null, Manifest: not null } &&
            FindStock(selected, stock.Version)?.Id == stock.Id, Contracts.Error);
        Disk.Space(Root, 2 * stock.Bytes + 4 * release.Server.Bytes + (64L << 20));
        var zip = await ReleaseZip(selected, false, work);
        using var locked = File.OpenRead(zip);
        Require(locked.Length == release.Server.Bytes && Disk.Transfer(zip, null, OfcmRelease.ServerBinary, work,
            "核对发布摘要").Sha256 == release.Server.Sha256, Contracts.Error);
        var root = Combine(stage.Path, "prebuilt");
        using (var archive = new ZipArchive(locked, ZipArchiveMode.Read, true))
        {
            var names = archive.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
            Require(archive.Entries.Count == BinaryFiles.Length + 1 && names.SetEquals(BinaryFiles.Append(OfcmRelease.Contract)) &&
                archive.GetEntry(OfcmRelease.Contract)!.Length == release.Manifest.Bytes, Contracts.Error);
        }
        Archives.Unpack(zip, root, work, max:512L << 20, maxEntries:BinaryFiles.Length + 1);
        var path = Combine(root, OfcmRelease.Contract);
        Require(Disk.Sha(path) == release.Manifest.Sha256, Contracts.Error);
        using var doc = Contracts.Parse(File.ReadAllBytes(path));
        var manifest = doc.RootElement;
        Require(PublishedRevision(selected.Commit, selected.Date, selected.Title, release, manifest) == selected, Contracts.Error);
        var entries = manifest.GetProperty("files");
        foreach (var name in BinaryFiles)
        {
            var item = Disk.Transfer(Disk.Child(root, name), null, name, work, "核对发布摘要");
            Require(item.Bytes > 0 && entries.GetProperty(name).GetString() == item.Sha256, Contracts.Error);
        }

        var result = Combine(stage.Path, "result");
        DeployPackage(stock, result, work);
        selected.Host!.Resources!.Verify(result, work);
        foreach (var name in BinaryFiles.Append(OfcmRelease.Contract))
            File.Copy(Disk.Child(root, name), Disk.Child(result, name), true);

        // Stock manifests describe different executables. Retain their origin in
        // a receipt, never report the resource donor as the running server.
        File.Delete(Combine(result, "rf4ss-core.json"));
        File.Delete(Combine(result, "rf4ss-compatibility.json"));
        var pair = new ServerPair(stock.Version, stock.Digest, selected.Simulator, selected.Commit,
            release.Server.Sha256, release.Manifest.Sha256);
        WriteBuildIdentity(result, selected);
        Disk.Write(Combine(result, "ofcm-install.json"), pair);
        return Collect(result, stage, "enhanced", selected.ServerVersion, "OFCM 预编译增强版", selected.Game,
            selected.Commit, work, serverApi:selected.Api, host:selected.Host, pair:pair);
    }

    private static void WriteBuildIdentity(string result, BuildRevision r)
    {
        Disk.Write(Combine(result, "rf4ss-build.json"), new {
            schema=1, component="rf4ss", channel="enhanced", version=r.ServerVersion, commit=r.Simulator,
            game=r.Game, host_api=r.Host?.HostApi, capabilities=r.Host?.Capabilities,
            resources=r.Host?.Resources is {} files ? new Dictionary<string,string> {
                [ServerResources.Database]=files.Static, [ServerResources.Catalog]=files.Parts } : null,
            overlay_commit=r.Commit, overlay_api=r.Api
        });
    }
}
