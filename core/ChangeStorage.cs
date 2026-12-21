using static Rf4Hub.SharedAssets;

namespace Rf4Hub;

// Compute new timestamps and files to retire without changing a base or its index.
// The caller may retire unreferenced pool paths only after publishing the new source.
internal sealed class StorageConversion(AssetFiles files, int schema)
{
    internal (List<FileRecord> Updated, List<string> Retire) Prepare(ClientBase item, ClientBase next,
        IReadOnlyList<FileRecord> records, IReadOnlyDictionary<string, List<string>> uses, string stage, Work work)
    {
        var updated = new List<FileRecord>(records.Count);
        var retire = new List<string>();
        if (!next.Linked)
            Disk.Space(files.Root, records.Where(f => f.Shared && !File.Exists(files.Pool(f))).Sum(f => f.Bytes));
        long done = 0;
        foreach (var f in records)
        {
            work.Token.ThrowIfCancellationRequested();
            if (!f.Shared)
            {
                updated.Add(f);
                continue;
            }
            var pool = files.Pool(f);
            Disk.NoLinks(pool);
            string path;
            if (next.Linked)
            {
                path = Disk.Child(next.Source, f.Path);
                Disk.NoLinks(path);
                Require(File.Exists(path) && new FileInfo(path).Length == f.Bytes, "原资源缺失或大小发生变化：" + f.Path);
                using var hold = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                Require(GetFileInformationByHandle(hold, out var info) && info.Links == 1 &&
                    !File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly), "原资源不可链接：" + f.Path);
                Require(Disk.Transfer(path, null, f.Path, work, "核对原游戏资源", done, item.SharedBytes).Sha256 == f.Sha256,
                    "原游戏版本已有变化：" + f.Path);
                if (uses.TryGetValue(pool, out var owners) && owners.All(x => x == item.Id)) retire.Add(pool);
            }
            else if (File.Exists(pool))
            {
                RequireProtected(pool, f);
                Require(Disk.Transfer(pool, null, f.Path, work, "校验已有托管资源", done, item.SharedBytes).Sha256 == f.Sha256,
                    "共享资源不一致：" + f.Path);
                path = pool;
            }
            else
            {
                path = Disk.Child(stage, f.Path);
                var copied = Disk.Transfer(files.Linked(schema, item, f), path, f.Path, work, "复制到资料库", done, item.SharedBytes);
                Require(copied.Sha256 == f.Sha256 && SharedAssets.Protect(path), "托管文件校验或写保护失败：" + f.Path);
            }
            updated.Add(f with { VerifiedWrite = File.GetLastWriteTimeUtc(path).Ticks });
            done += f.Bytes;
        }
        return (updated, retire);
    }
}

public sealed partial class Vault
{
    // The base id and file digests stay fixed, including references held by
    // worlds and backups. Publish the new source before retiring old data.
    public ClientBase ChangeStorage(string id, bool linked, string? directory, Work work)
    {
        var item = State.Base(id);
        Require(State.Schema >= 2 && item.Proof == "package" && item.Channel == Standalone.Channel &&
            item.Healthy && item.Linked != linked && item.SharedBytes > 0, "请先核对游戏文件和当前存放方式。");
        EnsurePathIdle(Root);
        ReturnAssets();
        var records = Index("bases", id);
        Require(records.Count == item.Count && records.Where(f => f.Shared).Sum(f => f.Bytes) == item.SharedBytes,
            "游戏文件索引不完整，请重新校验。");
        var next = item with { Linked = linked };
        if (linked)
        {
            var scan = Scan(directory ?? item.Source, false, null, work);
            Require(scan.Verdict == "package" && scan.Build == item.Build && scan.LinkableBytes > 0,
                scan.LinkReason.Length != 0 ? scan.LinkReason : "请选择同一版本、同一 NTFS 卷上的游戏目录。");
            next = next with { Source = scan.Directory, SteamSource = scan.SteamSource };
        }
        var uses = PoolReferences();
        using var stage = new Stage(this);
        var conversion = new StorageConversion(assetFiles, State.Schema);
        var (updated, retire) = conversion.Prepare(item, next, records, uses, stage.Path, work);
        work.Token.ThrowIfCancellationRequested();
        EnsurePathIdle(Root);
        if (!linked) PoolImport(stage.Path, updated);
        var index = Combine(Location("bases", id), "index.json");
        var previousSchema = State.Schema;
        var position = State.Bases.IndexOf(item);
        Disk.Write(index, updated);
        try
        {
            State.Schema = 3;
            State.Bases[position] = next;
            Commit("更改存放方式", linked ? "已链接原目录" : "已独立托管");
        }
        catch
        {
            State.Schema = previousSchema;
            State.Bases[position] = item;
            Disk.Write(index, records);
            throw;
        }
        foreach (var file in retire)
        {
            Disk.NoLinks(file);
            File.Delete(file);
        }
        return next;
    }
}
