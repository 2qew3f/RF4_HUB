using Microsoft.Win32.SafeHandles;
namespace Rf4Hub;

// Linked bases keep the user's original files outside the managed pool.
// Only the active client receives aliases. Never change ACLs or attributes on them.
public sealed partial class Vault
{
    private readonly List<SafeFileHandle> linkedLocks = [];
    public bool HoldingLinks => linkedLocks.Count != 0;
    private void ReleaseLocks()
    {
        foreach (var handle in linkedLocks) handle.Dispose();
        linkedLocks.Clear();
    }
    private bool SameNtfs(string directory)
    {
        var drive = GetPathRoot(Root)!;
        return OperatingSystem.IsWindows() && CI.Equals(GetPathRoot(directory), drive)
            && new DriveInfo(drive).DriveFormat == "NTFS";
    }
    private (long Bytes, string Reason) LinkOffer(string root, List<SteamDepot.Entry> entries)
    {
        if (State.Schema < 2) return (0, "请先在存储空间中整理旧版资源。");
        if (!SameNtfs(root)) return (0, "游戏和资料库需在同一个 NTFS 卷上。可在设置中更改资料库位置。");
        long total = 0;
        foreach (var e in entries.Where(e => e.Sha1.Length > 0 && SharedAssets.Eligible(e.Rel, e.Size)))
        {
            var path = Disk.Child(root, e.Rel);
            Disk.NoLinks(path);
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length != e.Size) return (0, "请修复缺失或大小异常的资源：" + e.Rel);
                using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (!GetFileInformationByHandle(file, out var identity) || identity.Links != 1 || info.IsReadOnly)
                    return (0, "原资源为只读或已有链接，请选独立托管：" + e.Rel);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (0, "原游戏文件被占用或无法读取，请结束更新后重试。");
            }
            total += e.Size;
        }
        return (total, total == 0 ? "此版本没有符合条件的大型资源。" : "");
    }
    private string LinkedPath(ClientBase b, FileRecord f)
    {
        Require(b.Linked && State.Schema == 3 && b.Channel == Standalone.Channel && b.Proof == "package" &&
            f.Shared && SharedAssets.Eligible(f.Path, f.Bytes), "外部资源记录无效。");
        Require(IsPathFullyQualified(b.Source) && SameNtfs(b.Source) && !Disk.Inside(Root,b.Source) &&
            !Disk.Inside(b.Source,Root) && !CI.Equals(b.Source,Root), "请在游戏文件详情中重新选择同一 NTFS 盘上的游戏目录。");
        var path = Disk.Child(b.Source, f.Path);
        Disk.NoLinks(path);
        return path;
    }
    private void CheckAsset(ClientBase b, FileRecord f, string path)
    {
        if (!b.Linked)
        {
            RequireAsset(path, f);
            return;
        }
        var info = new FileInfo(path);
        Require(CI.Equals(LinkedPath(b,f),path) && info.Exists && info.Length == f.Bytes &&
            (info.LastWriteTimeUtc.Ticks == f.VerifiedWrite || Disk.Sha(path) == f.Sha256),
            "原游戏资源缺失或已更新：" + f.Path + "。请在「游戏文件 → 详情」重新定位同一版本。");
    }
    internal FileRecord ReferenceAsset(string source, SteamDepot.Entry entry, Work work, long offset, long total)
    {
        Require(entry.Sha1.Length != 0 && SameNtfs(source) && SharedAssets.Eligible(entry.Rel, entry.Size),
            "仅支持同盘游戏的大型游戏资源。");
        Disk.NoLinks(source);
        using var hold = File.OpenHandle(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(GetFileInformationByHandle(hold, out var identity) && identity.Links == 1 &&
            !File.GetAttributes(source).HasFlag(FileAttributes.ReadOnly), "原资源已存在其他链接或为只读，请改用独立托管：" + entry.Rel);
        var verified = Disk.Transfer(source, null, entry.Rel, work, "核验原目录资源", offset, total, entry.Sha1);
        return verified with { Shared = true, VerifiedWrite = File.GetLastWriteTimeUtc(source).Ticks };
    }
    private void AttachLinks(World w, ClientBase b, Work work)
    {
        var files = Index("bases", b.Id).Where(x => x.Shared).ToList();
        Require(files.Sum(f => f.Bytes) == b.SharedBytes && files.Count > 0, "外部资源清单不完整。");
        var paths = new List<(string Source, string Target)>();
        var locks = new List<SafeFileHandle>();
        try
        {
            foreach (var f in files)
            {
                work.Token.ThrowIfCancellationRequested();
                var source = LinkedPath(b, f);
                var target = InClient(w.Id,f);
                Disk.NoLinks(target);
                Require(File.Exists(source), "原游戏资源已移动或删除，请重新定位游戏目录：" + f.Path);
                var handle = File.OpenHandle(source, FileMode.Open, FileAccess.Read, FileShare.Read);
                locks.Add(handle);
                CheckAsset(b, f, source);
                var present = File.Exists(target);
                Require(GetFileInformationByHandle(handle, out var info) && info.Links == (present ? 2u : 1u)
                    && (!present || SameFile(source,target)), "资源已有其他链接或同名文件，已停止启动：" + f.Path);
                if (!present) paths.Add((source,target));
            }
            foreach (var (source,target) in paths)
            {
                work.Token.ThrowIfCancellationRequested();
                Directory.CreateDirectory(GetDirectoryName(target)!);
                Require(SharedAssets.LinkExternal(source,target) && SameFile(source,target),
                    "无法链接原游戏资源，请确认原目录与资料库在同一 NTFS 卷并且允许创建链接。");
            }
            ReleaseLocks();
            linkedLocks.AddRange(locks);
            locks.Clear();
        }
        finally { foreach (var h in locks) h.Dispose(); }
    }
    private void DetachLinks(World w, ClientBase b)
    {
        ReleaseLocks();
        foreach (var f in Index("bases", b.Id).Where(f=>f.Shared))
        {
            var actual = InClient(w.Id,f);
            Disk.NoLinks(actual);
            if (!File.Exists(actual)) continue;
            var source = LinkedPath(b,f);
            if (File.Exists(source) && SameFile(source,actual))
                File.Delete(actual);
            else
            {
                // After an interrupted session an updater may have replaced the
                // original. Preserve the last copy rather than deleting by name.
                var keep = Disk.Child(Combine(Root,"recovery", NewId()), f.Path);
                Disk.NoLinks(keep);
                Directory.CreateDirectory(GetDirectoryName(keep)!);
                File.Move(actual,keep);
            }
        }
    }

    public ClientBase Relink(string id, string path, Work work)
    {
        var b = State.Base(id);
        Require(b.Linked, "这份游戏文件使用独立托管。");
        ReturnAssets();
        var scan = Scan(path, false, null, work);
        Require(scan.Verdict == "package" && scan.Build == b.Build && scan.LinkableBytes > 0,
            "请选择同盘、同版本的游戏目录。");
        var candidate = b with { Source = scan.Directory, SteamSource = scan.SteamSource };
        var original = State.Bases.IndexOf(b);
        State.Bases[original] = candidate;
        try
        {
            var updated = VerifyBase(id, work);
            Require(updated.Healthy, "资源与导入时不一致，请找回同版本的游戏文件。");
            return updated;
        }
        catch
        {
            State.Bases[original] = b;
            Commit();
            throw;
        }
    }
}
