namespace Rf4Hub;

public sealed partial class Vault
{
    internal record Donor(string Source, FileRecord File);

    internal Dictionary<long, List<Donor>> ProtectedAssets()
    {
        var pool = new Dictionary<long, List<Donor>>();
        foreach (var b in State.Bases.Where(b => b.Healthy && !b.Linked && b.Proof is "depot" or "package"))
        {
            foreach (var asset in Index("bases", b.Id).Where(x => x.Shared))
            {
                if (!pool.TryGetValue(asset.Bytes, out var bucket))
                    pool[asset.Bytes] = bucket = [];
                bucket.Add(new(ReadBaseFile(b.Id, asset), asset));
            }
        }
        return pool;
    }

    // Size is only a cheap prefilter. Verify the *incoming* asset using the new
    // depot, then match its SHA-256 to an already trusted and protected asset.
    internal FileRecord MaterializeAsset(string source, string output, SteamDepot.Entry entry,
        Dictionary<long, List<Donor>> pool, Work work, long offset, long total)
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
        Disk.Space(Root, entry.Size);
        var record = Disk.Transfer(source, output, entry.Rel, work, "建立独立基底", offset, total, entry.Sha1 == "" ? null : entry.Sha1);
        bool shared = shareable && SharedAssets.Protect(output);
        return record with
        {
            Shared = shared,
            VerifiedWrite = File.GetLastWriteTimeUtc(output).Ticks
        };
    }
}
