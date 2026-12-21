namespace Rf4Hub;

// A verified file list and its metadata. Only Vault publishes a staged record.
internal sealed class StagedPackage(IReadOnlyList<FileRecord> files, string kind, string version,
    string label, string gameVersion, string origin, ModInfo? mod = null, string? serverApi = null,
    string[]? clientFeatures = null, HostContract? host = null, ServerPair? pair = null, string? clientArchive = null)
{
    internal IReadOnlyList<FileRecord> Files { get; } = Array.AsReadOnly(files.ToArray());
    private readonly string digest = Disk.Digest(files);

    internal static string RecordPath(string stage) => Combine(stage, "record");
    internal static string Payload(string stage) => Combine(RecordPath(stage), "files");

    // A framework or enhanced build also pins its provenance. Other packages
    // reuse the first matching payload even when imported from another source.
    internal Package? FindExisting(IReadOnlyList<Package> packages) =>
        packages.FirstOrDefault(p => p.Kind == kind && p.Digest == digest &&
            (kind is not ("framework" or "enhanced") || p.Source == origin && p.ClientArchive == clientArchive));

    internal Package Describe(string id, string created) =>
        new(id, kind, version, label, digest, Files.Sum(f => f.Bytes), created, gameVersion, mod, origin,
            serverApi, clientFeatures, host, pair, clientArchive);

    internal static StagedPackage CollectServer(string source, string stage, Work work, string version,
        string gameVersion, string origin, HostContract? host, Func<string, bool>? skip = null) =>
        new(CopyServer(source, stage, work, skip), "server", version, "社区原版", gameVersion, origin, host: host);

    internal static StagedPackage CollectEnhanced(string source, string stage, Work work, BuildRevision revision,
        ServerPair? pair = null) =>
        new(CopyServer(source, stage, work), "enhanced", revision.ServerVersion,
            pair == null ? "OFCM 增强版" : "OFCM 预编译增强版", revision.Game, revision.Commit,
            serverApi: revision.Api, host: revision.Host, pair: pair);

    private static List<FileRecord> CopyServer(string source, string stage, Work work, Func<string, bool>? skip = null)
    {
        var records = Disk.CopyTree(source, Payload(stage), work, "核对并收录组件", skip);
        Require(records.Count > 0, "组件内容为空。");
        return records;
    }
}
