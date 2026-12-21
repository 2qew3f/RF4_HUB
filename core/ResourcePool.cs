using static Rf4Hub.SharedAssets;

namespace Rf4Hub;

// File operations never publish a borrower, a schema change or a base index.
// Look up the current owner only when the protected file is absent from the pool.
internal sealed class ResourcePool(AssetFiles paths, Func<string, ClientBase> findBase, Func<string, World> findWorld)
{
    internal string Resolve(string id, FileRecord f, int schema, string? borrower)
    {
        if (!f.Shared || schema == 1)
            return paths.Base(id, f);
        var b = findBase(id);
        if (b.Linked) return paths.Linked(schema, b, f);
        var home = paths.Pool(f);
        if (File.Exists(home) || borrower == null)
            return home;
        var owner = findWorld(borrower);
        if (findBase(owner.Setup.BaseId).Linked || owner.Setup.BaseId != id && !paths.Shared(owner.Setup.BaseId).Any(x =>
                x.Path == f.Path && x.Sha256 == f.Sha256))
            return home;
        return paths.Client(owner.Id, f);
    }

    private static void Relocate(string source, string target, FileRecord f)
    {
        RequireProtected(source, f);
        Disk.NoLinks(target);
        Require(!Path.Exists(target), "目标位置已有文件，已保留两边内容：" + f.Path);
        Directory.CreateDirectory(GetDirectoryName(target)!);
        File.Move(source, target);
    }

    internal void Checkout(World world, Work work)
    {
        work.Report("准备本次使用的共享资源");
        foreach (var f in paths.Shared(world.Setup.BaseId))
        {
            work.Token.ThrowIfCancellationRequested();
            var home = paths.Pool(f);
            var actual = paths.Client(world.Id, f);
            if (File.Exists(home))
                Relocate(home, actual, f);
            else
                RequireProtected(actual, f);
        }
    }

    internal void Return(World world)
    {
        foreach (var f in paths.Shared(world.Setup.BaseId))
        {
            var home = paths.Pool(f);
            var actual = paths.Client(world.Id, f);
            if (!File.Exists(home))
                Relocate(actual, home, f);
            else
                RequireProtected(home, f);
        }
    }

    // Before changing the legacy schema, prove that every alias slated for
    // removal is a link to the retained NTFS file, never just equal content.
    internal void Gather(IReadOnlyList<ClientBase> bases, IReadOnlyList<World> worlds, bool apply)
    {
        var anchors = new Dictionary<string, string>(CI);
        foreach (var b in bases.Where(b => b.SharedBytes > 0))
        {
            var shared = paths.Shared(b.Id).ToArray();
            Require(shared.Sum(x => x.Bytes) == b.SharedBytes, "基底共享资源清单不完整。");
            var borrowers = worlds.Where(w => w.Setup.BaseId == b.Id && w.Shared > 0).ToArray();
            foreach (var f in shared)
            {
                var pool = paths.Pool(f);
                var src = paths.Base(b.Id, f);
                Disk.NoLinks(pool);
                Disk.NoLinks(src);
                if (!anchors.TryGetValue(pool, out var keep))
                {
                    keep = File.Exists(pool) ? pool : src;
                    RequireProtected(keep, f);
                    if (apply && keep != pool)
                    {
                        Relocate(keep, pool, f);
                        keep = pool;
                    }
                    anchors.Add(pool, keep);
                }
                foreach (var path in borrowers.Select(w => paths.Client(w.Id, f)).Prepend(src))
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

    // Imported bases may contain staged donor links. Move new assets only
    // after full verification, before publishing the base directory.
    internal void Import(string files, IEnumerable<FileRecord> entries, int schema)
    {
        if (schema < 2)
            return;
        foreach (var f in entries.Where(f => f.Shared))
        {
            var src = Disk.Child(files, f.Path);
            var dest = paths.Pool(f);
            Disk.NoLinks(src);
            Disk.NoLinks(dest);
            if (!File.Exists(src))
                continue;
            if (File.Exists(dest))
            {
                RequireProtected(dest, f);
                if (!SameFile(src, dest))
                    Require(Disk.Sha(dest) == f.Sha256 && Disk.Sha(src) == f.Sha256, "资源内容冲突。");
                File.Delete(src);
            }
            else
                Relocate(src, dest, f);
        }
    }

    internal Dictionary<string, List<string>> References(IReadOnlyList<ClientBase> bases, int schema, string? borrower)
    {
        var map = new Dictionary<string, List<string>>(CI);
        if (schema >= 2)
            foreach (var b in bases.Where(x => !x.Linked && x.SharedBytes > 0))
                foreach (var f in paths.Shared(b.Id))
                {
                    string file = Resolve(b.Id, f, schema, borrower);
                    if (!map.TryGetValue(file, out var uses))
                        map[file] = uses = [];
                    uses.Add(b.Id);
                }
        return map;
    }
}

public sealed partial class Vault
{
    internal string ReadBaseFile(string id, FileRecord f) =>
        resourcePool.Resolve(id, f, State.Schema, State.ResourceWorld);

    internal void PoolImport(string files, IEnumerable<FileRecord> entries) =>
        resourcePool.Import(files, entries, State.Schema);

    private Dictionary<string, List<string>> PoolReferences() =>
        resourcePool.References(State.Bases, State.Schema, State.ResourceWorld);

    // Reserve ownership before the first move and release it only after the last.
    // A partially completed move can be retried from either location.
    public void ReturnAssets()
    {
        if (State.ResourceWorld is not { } id) return;
        EnsureOffline(id);
        var w = State.World(id);
        var b = State.Base(w.Setup.BaseId);
        if (b.Linked) externalLinks.Detach(id, b, State.Schema);
        else resourcePool.Return(w);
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
            try { externalLinks.Attach(w.Id, b, State.Schema, work); }
            catch
            {
                // No service has been started on a fresh checkout. When
                // reconnecting to a live world we must keep its links in place.
                if (!HoldingLinks && Runtime().WorldId != w.Id) ReturnAssets();
                throw;
            }
            return;
        }
        resourcePool.Checkout(w, work);
    }

    public void CompactAssets()
    {
        Require(OperatingSystem.IsWindows(), "当前系统不支持资源整理。");
        if (State.Schema >= 2 && !State.Packing)
            return;
        EnsurePathIdle(Root);
        if (State.Schema == 1)
        {
            resourcePool.Gather(State.Bases, State.Worlds, apply: false);
            State.Schema = 2;
            State.Packing = true;
            Commit();
        }
        resourcePool.Gather(State.Bases, State.Worlds, apply: true);
        State.Packing = false;
        Commit("整理资料库", "共享资源按文件集中存储");
    }
}
