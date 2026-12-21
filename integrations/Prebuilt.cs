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

    private bool KnownPair(Package package, string? stock = null) => package.Pair != null &&
        State.Revisions.Any(r => Supported(r) && (stock == null || r.Stock == stock) && BuildCatalog.MatchesPair(package, r));

    internal IEnumerable<string> ResourceTags(BuildRevision r) => BuildIndex.ResourceTags(r);

    private async Task<Package> InstallPrebuilt(Package stock, BuildRevision selected, Stage stage, Work work)
    {
        var release = selected.Release!;
        Require(Supported(selected) && release is { Server: not null, Manifest: not null } &&
            BuildIndex.FindStock(selected, stock.Version)?.Id == stock.Id, Contracts.Error);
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
        PackagesForDeployment().Deploy(stock, result, work);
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
        return RegisterPackage(stage, StagedPackage.CollectEnhanced(result, stage.Path, work, selected, pair), work);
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
