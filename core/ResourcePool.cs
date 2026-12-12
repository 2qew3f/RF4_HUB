namespace Rf4Hub;

// A protected asset has one directory entry, in resources or the current
// client's tree. Its checksum and relative path are the same in both states.
// The persisted borrower is set *before* checkout and cleared *after* return.
// A crash between two same-volume renames therefore leaves both paths known.
public sealed partial class Vault
{
    private string PoolPath(FileRecord f)
    {
        Require(f.Shared && SharedAssets.Eligible(f.Path, f.Bytes) && f.Sha256.Length == 64 && f.Sha256.All(Uri.IsHexDigit),
            "共享清单包含不受支持的条目。");
        return Disk.Child(Combine(Root, "resources", f.Sha256), f.Path);
    }

    private string InClient(string id, FileRecord f) => Disk.Child(Combine(WorldPath(id), "client"), f.Path);
    private static bool SameFile(string a, string b)
    {
        using var first = File.OpenHandle(a, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var second = File.OpenHandle(b, FileMode.Open, FileAccess.Read, FileShare.Read);
        return GetFileInformationByHandle(first, out var left) && GetFileInformationByHandle(second, out var right)
            && left.Links > 1 && (left.Volume, left.IndexHigh, left.IndexLow) == (right.Volume, right.IndexHigh, right.IndexLow);
    }

    internal string ReadBaseFile(string id, FileRecord f)
    {
        if (!f.Shared || State.Schema == 1)
            return Disk.Child(BasePath(id), f.Path);
        var b = State.Base(id);
        if (b.Linked) return LinkedPath(b,f);
        var home = PoolPath(f);
        if (File.Exists(home) || State.ResourceWorld == null)
            return home;
        var owner = State.World(State.ResourceWorld);
        if (State.Base(owner.Setup.BaseId).Linked || owner.Setup.BaseId != id && !Index("bases", owner.Setup.BaseId).Any(x =>
                x.Shared && x.Path == f.Path && x.Sha256 == f.Sha256))
            return home;
        return InClient(owner.Id, f);
    }

    private static void RequireAsset(string path, FileRecord f)
    {
        Disk.NoLinks(path);
        var info = new FileInfo(path);
        Require(info.Exists && info.Length == f.Bytes && SharedAssets.Protected(path),
            "共享资源缺失或写保护异常：" + f.Path);
        if (info.LastWriteTimeUtc.Ticks != f.VerifiedWrite)
            Require(Disk.Sha(path) == f.Sha256, "共享资源校验失败：" + f.Path);
    }

    private static void Relocate(string source, string target, FileRecord f)
    {
        RequireAsset(source, f);
        Disk.NoLinks(target);
        Require(!Path.Exists(target), "目标位置已有文件，已保留两边内容：" + f.Path);
        Directory.CreateDirectory(GetDirectoryName(target)!);
        File.Move(source, target);
    }
    public void ReturnAssets()
    {
        if (State.ResourceWorld is not { } id)
            return;
        EnsureOffline(id);
        var w = State.World(id);
        var b = State.Base(w.Setup.BaseId);
        if (b.Linked) DetachLinks(w,b);
        else foreach (var f in Index("bases", w.Setup.BaseId).Where(x => x.Shared))
        {
            var home = PoolPath(f);
            var actual = InClient(id, f);
            if (!File.Exists(home))
                Relocate(actual, home, f);
            else
                RequireAsset(home, f);
        }
        State.ResourceWorld = null;
        try { Commit(); }
        catch { State.ResourceWorld = id; throw; }
    }

    internal void ActivateAssets(World w, Work work)
    {
        if (State.Schema == 1 || w.Shared == 0)
            return;
        if (State.ResourceWorld != w.Id)
        {
            ReturnAssets();
            EnsureOffline(w.Id);
            State.ResourceWorld = w.Id;
            try { Commit(); }
            catch { State.ResourceWorld = null; throw; }
        }
        var b = State.Base(w.Setup.BaseId);
        if (b.Linked)
        {
            work.Report("连接并锁定原游戏资源");
            try { AttachLinks(w,b,work); }
            catch
            {
                // No service has been started on a fresh checkout. When
                // reconnecting to a live world we must keep its links in place.
                if (!HoldingLinks && Runtime().WorldId != w.Id) ReturnAssets();
                throw;
            }
            return;
        }
        work.Report("准备本次使用的共享资源");
        foreach (var f in Index("bases", w.Setup.BaseId).Where(x => x.Shared))
        {
            work.Token.ThrowIfCancellationRequested();
            var home = PoolPath(f);
            var actual = InClient(w.Id, f);
            if (File.Exists(home))
                Relocate(home, actual, f);
            else
                RequireAsset(actual, f);
        }
    }

    // Before changing the legacy schema, prove that every alias slated for
    // removal is a link to the retained NTFS file, never just equal content.
    private void GatherAssets(bool apply)
    {
        var anchors = new Dictionary<string, string>(CI);
        foreach (var b in State.Bases.Where(b => b.SharedBytes > 0))
        {
            var shared = Index("bases", b.Id).Where(x => x.Shared).ToArray();
            Require(shared.Sum(x => x.Bytes) == b.SharedBytes, "基底共享资源清单不完整。");
            var borrowers = State.Worlds.Where(w => w.Setup.BaseId == b.Id && w.Shared > 0).ToArray();
            foreach (var f in shared)
            {
                var pool = PoolPath(f);
                var src = Disk.Child(BasePath(b.Id), f.Path);
                Disk.NoLinks(pool);
                Disk.NoLinks(src);
                if (!anchors.TryGetValue(pool, out var keep))
                {
                    keep = File.Exists(pool) ? pool : src;
                    RequireAsset(keep, f);
                    if (apply && keep != pool)
                    {
                        Relocate(keep, pool, f);
                        keep = pool;
                    }
                    anchors.Add(pool, keep);
                }
                foreach (var path in borrowers.Select(w => InClient(w.Id, f)).Prepend(src))
                {
                    Disk.NoLinks(path);
                    if (CI.Equals(path, keep) || !File.Exists(path))
                        continue;
                    Require(SameFile(keep, path), "发现独立文件，已停止整理并保留原件：" + f.Path);
                    if (apply)
                        File.Delete(path);
                }
            }
        }
    }

    public void CompactAssets()
    {
        Require(OperatingSystem.IsWindows(), "当前系统不支持资源整理。");
        if (State.Schema >= 2 && !State.Packing)
            return;
        EnsurePathIdle(Root);
        if (State.Schema == 1)
        {
            GatherAssets(false);
            State.Schema = 2;
            State.Packing = true;
            Commit();
        }
        GatherAssets(true);
        State.Packing = false;
        Commit("整理资料库", "共享资源按文件集中存储");
    }
    // Imported bases may contain staged donor links. Move new assets only
    // after full verification, before publishing the base directory.
    internal void PoolImport(string files, IEnumerable<FileRecord> entries)
    {
        if (State.Schema < 2)
            return;
        foreach (var f in entries.Where(f => f.Shared))
        {
            var src = Disk.Child(files, f.Path);
            var dest = PoolPath(f);
            Disk.NoLinks(src);
            Disk.NoLinks(dest);
            if (!File.Exists(src))
                continue;
            if (File.Exists(dest))
            {
                RequireAsset(dest, f);
                if (!SameFile(src, dest))
                    Require(Disk.Sha(dest) == f.Sha256 && Disk.Sha(src) == f.Sha256, "资源内容冲突。");
                File.Delete(src);
            }
            else
                Relocate(src, dest, f);
        }
    }

    private Dictionary<string, List<string>> PoolReferences()
    {
        var map = new Dictionary<string, List<string>>(CI);
        if (State.Schema >= 2)
            foreach (var b in State.Bases.Where(x => !x.Linked && x.SharedBytes > 0))
                foreach (var f in Index("bases", b.Id).Where(x => x.Shared))
                {
                    string file = ReadBaseFile(b.Id, f);
                    if (!map.TryGetValue(file, out var uses))
                        map[file] = uses = [];
                    uses.Add(b.Id);
                }
        return map;
    }
}
