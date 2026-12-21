namespace Rf4Hub;

// Vault holds the archive open from the outer hash check through registration.
internal sealed class ServerImport
{
    private enum Layout { Standalone, Core, Offline }
    private readonly string zip;
    private readonly ServerRelease release;
    private readonly Layout layout;
    private readonly string origin;

    private ServerImport(string zip, ServerRelease release, Layout layout)
    {
        this.zip = zip;
        this.release = release;
        this.layout = layout;
        origin = layout switch
        {
            Layout.Core => "core:" + release.Sha256,
            Layout.Offline => "offline",
            _ => "OpenFisherCommunity"
        };
    }

    internal static ServerImport Inspect(FileStream archive, Func<IReadOnlyList<ServerRelease>> currentReleases,
        OfflineResource? pin, ServerRelease? expected, string? expectedHash, Work work)
    {
        var zip = archive.Name;
        var sha = Disk.Transfer(zip, null, "服务端完整包", work).Sha256;
        var bytes = archive.Length;
        Require(expectedHash == null || expectedHash == sha, "服务版本已变化，请重新检查。");
        // Hashing reports progress and may yield to a library reload.
        var releases = currentReleases();
        if (pin != null && pin.Bytes == bytes && pin.Sha256 == sha &&
            releases.FirstOrDefault(pin.Matches) is {} approved)
        {
            Require(expected == null || expected == approved, "服务版本已变化，请重新检查。");
            return new(zip, approved, Layout.Offline);
        }
        var rel = releases.FirstOrDefault(x => x.Sha256 == sha && x.Bytes == bytes ||
            x.Standalone is {} full && full.Sha256 == sha && full.Bytes == bytes);
        Require(rel != null, "完整包与已收录版本不匹配。请先检查社区发布版本，再重新选择原始 ZIP。");
        Require(expected == null || expected == rel, "服务版本已变化，请重新检查。");
        return new(zip, rel, rel.CoreCommit != null && rel.Sha256 == sha ? Layout.Core : Layout.Standalone);
    }

    // Generated credentials change the payload digest. Reuse the prior identity
    // for the same verified core or offline resources before initializing another.
    internal Package? FindInitialized(IReadOnlyList<Package> packages) =>
        layout == Layout.Standalone ? null : packages.FirstOrDefault(x => x.Kind == "server" &&
            x.Version == release.Tag && x.GameVersion == release.GameVersion && x.Source == origin);

    internal StagedPackage Prepare(string stage, Work work, OfflineResources resources)
    {
        if (layout == Layout.Standalone)
        {
            var extract = Combine(stage, "extract");
            Archives.Unpack(zip, extract, work, serverPackage: true);
            var root = Archives.FindRoot(extract, "bin/launcher.exe");
            var standaloneHost = ServerManifest.VerifyStandalone(root, release, work);
            return StagedPackage.CollectServer(root, stage, work, release.Tag, release.GameVersion, origin, standaloneHost,
                skip: f => CI.Equals(GetFileName(f), "data") || CI.Equals(GetFileName(f), "logs"));
        }

        var source = Combine(stage, "resources");
        HostContract? host = null;
        if (layout == Layout.Core)
        {
            Archives.Unpack(zip, source, work, max: 512L << 20, maxEntries: ServerManifest.CoreFiles.Length + 1);
            host = ServerManifest.VerifyCore(source, release, work);
        }
        else Archives.Unpack(zip, source, work, serverPackage: true);
        resources.Initialize(source, work);
        return StagedPackage.CollectServer(source, stage, work, release.Tag, release.GameVersion, origin, host);
    }
}
