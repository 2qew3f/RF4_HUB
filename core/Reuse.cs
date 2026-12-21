namespace Rf4Hub;

internal static class AssetReuse
{
    internal record Donor(string Source, FileRecord File);

    internal static Dictionary<long, List<Donor>> Donors(AssetFiles paths, IReadOnlyList<ClientBase> bases,
        Func<string, FileRecord, string> readBaseFile)
    {
        var pool = new Dictionary<long, List<Donor>>();
        foreach (var b in bases.Where(b => b.Healthy && !b.Linked && b.Proof is "depot" or "package"))
        {
            foreach (var asset in paths.Shared(b.Id))
            {
                if (!pool.TryGetValue(asset.Bytes, out var bucket))
                    pool[asset.Bytes] = bucket = [];
                bucket.Add(new(readBaseFile(b.Id, asset), asset));
            }
        }
        return pool;
    }

    // Size is only a cheap prefilter. Verify the *incoming* asset using the new
    // depot, then match its SHA-256 to an already trusted and protected asset.
    internal static FileRecord Materialize(string root, string source, string output, SteamDepot.Entry entry,
        IReadOnlyDictionary<long, List<Donor>> pool, Work work, long offset, long total)
    {
        bool shareable = entry.Sha1.Length != 0 && SharedAssets.Eligible(entry.Rel, entry.Size);
        if (shareable && pool.TryGetValue(entry.Size, out var bucket))
        {
            var verified = Disk.Transfer(source, null, entry.Rel, work, "比较不同构建的资源", offset, total, entry.Sha1);
            foreach (var donor in bucket.Where(d => d.File.Sha256 == verified.Sha256))
            {
                var file = new FileInfo(donor.Source);
                if (!file.Exists || file.Length != entry.Size)
                    continue;
                Disk.NoLinks(donor.Source);
                if (!SharedAssets.Protected(donor.Source))
                    continue;
                if (donor.File.VerifiedWrite != file.LastWriteTimeUtc.Ticks &&
                    Disk.Transfer(donor.Source, null, entry.Rel, work, "核对旧构建资源").Sha256 != verified.Sha256)
                    continue;
                if (SharedAssets.Link(donor.Source, output))
                    return verified with
                    {
                        Shared = true,
                        VerifiedWrite = file.LastWriteTimeUtc.Ticks
                    };
            }
        }
        Disk.Space(root, entry.Size);
        var record = Disk.Transfer(source, output, entry.Rel, work, "建立独立基底", offset, total, entry.Sha1 == "" ? null : entry.Sha1);
        bool shared = shareable && SharedAssets.Protect(output);
        return record with
        {
            Shared = shared,
            VerifiedWrite = File.GetLastWriteTimeUtc(output).Ticks
        };
    }

    internal static void Optimize(AssetFiles paths, string id, List<FileRecord> files, Work work)
    {
        long size = files.Where(f => !f.Shared && SharedAssets.Eligible(f.Path, f.Bytes)).Sum(f => f.Bytes);
        long n = 0;
        for (int i = 0; i < files.Count; i++)
        {
            var f = files[i];
            if (f.Shared || !SharedAssets.Eligible(f.Path, f.Bytes))
                continue;
            var path = paths.Base(id, f);
            Require(f.Sha256 == Disk.Transfer(path, null, f.Path, work, "检查可共享资源", n, size).Sha256, "基底文件变化，请完整检查。");
            if (SharedAssets.Protect(path))
                files[i] = f with
                {
                    Shared = true,
                    VerifiedWrite = File.GetLastWriteTimeUtc(path).Ticks
                };
            n += f.Bytes;
        }
    }
}

public sealed partial class Vault
{
    internal Dictionary<long, List<AssetReuse.Donor>> ProtectedAssets() =>
        AssetReuse.Donors(assetFiles, State.Bases, ReadBaseFile);

    internal FileRecord MaterializeAsset(string source, string output, SteamDepot.Entry entry,
        Dictionary<long, List<AssetReuse.Donor>> pool, Work work, long offset, long total) =>
        AssetReuse.Materialize(Root, source, output, entry, pool, work, offset, total);
}
