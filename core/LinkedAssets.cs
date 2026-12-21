using Microsoft.Win32.SafeHandles;
using static Rf4Hub.SharedAssets;

namespace Rf4Hub;

// Handles outlive an individual checkout and a library reload. Disposing this
// session only releases the locks. The recorded borrower owns any remaining aliases.
internal sealed class ExternalLinks(AssetFiles files) : IDisposable
{
    private readonly List<SafeFileHandle> linkedLocks = [];
    internal bool HoldingLinks => linkedLocks.Count != 0;
    public void Dispose() => ReleaseLocks();

    private void ReleaseLocks()
    {
        foreach (var handle in linkedLocks) handle.Dispose();
        linkedLocks.Clear();
    }

    internal static string LinkFailure(string rel, int code)
    {
        string reason = code switch
        {
            5 or 1314 => "Windows 拒绝创建硬链接。请检查原游戏文件的访问权限和资料库的写入权限，再重试。文件：",
            32 or 33 => "资源被占用。请退出游戏，等待更新结束后重试。文件：",
            17 => "游戏和资料库不在同一卷，请重新选择同一 NTFS 卷上的游戏目录。文件：",
            80 or 183 => "链接目标已存在，请检查环境目录中的同名文件。文件：",
            2 or 3 => "找不到链接路径，请检查原游戏目录和资料库位置。文件：",
            _ => "无法创建硬链接，请核对 Windows 错误码和文件路径。文件："
        };
        return $"{reason}{rel} (Windows {code})";
    }

    internal (long Bytes, string Reason) Probe(string stage, string root, IReadOnlyList<SteamDepot.Entry> entries, Work work)
    {
        long total = 0;
        foreach (var e in entries.Where(e => e.Sha1.Length > 0 && SharedAssets.Eligible(e.Rel, e.Size)))
        {
            work.Token.ThrowIfCancellationRequested();
            var path = Disk.Child(root, e.Rel);
            Disk.NoLinks(path);
            var probe = Combine(stage, NewId());
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length != e.Size) return (0, "请修复缺失或大小异常的资源：" + e.Rel);
                using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (!GetFileInformationByHandle(file, out var identity) || identity.Links != 1 || info.IsReadOnly)
                    return (0, "原资源为只读或已有链接，请选独立托管：" + e.Rel);
                int code = SharedAssets.LinkExternal(path, probe);
                if (code != 0) return (0, LinkFailure(e.Rel, code));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (0, "原游戏文件被占用或无法读取，请结束更新后重试。" + e.Rel);
            }
            // Close the source's no-delete handle before dropping the temporary alias.
            File.Delete(probe);
            total += e.Size;
        }
        return (total, total == 0 ? "此版本没有符合条件的大型资源。" : "");
    }

    internal FileRecord ReferenceAsset(string source, SteamDepot.Entry entry, Work work, long offset, long total)
    {
        Require(entry.Sha1.Length != 0 && files.SameNtfs(source) && SharedAssets.Eligible(entry.Rel, entry.Size),
            "仅支持同盘游戏的大型游戏资源。");
        Disk.NoLinks(source);
        using var hold = File.OpenHandle(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(GetFileInformationByHandle(hold, out var identity) && identity.Links == 1 &&
            !File.GetAttributes(source).HasFlag(FileAttributes.ReadOnly), "原资源已存在其他链接或为只读，请改用独立托管：" + entry.Rel);
        var verified = Disk.Transfer(source, null, entry.Rel, work, "核验原目录资源", offset, total, entry.Sha1);
        return verified with { Shared = true, VerifiedWrite = File.GetLastWriteTimeUtc(source).Ticks };
    }

    internal void Attach(string worldId, ClientBase b, int schema, Work work)
    {
        var entries = files.Shared(b.Id).ToList();
        Require(entries.Sum(f => f.Bytes) == b.SharedBytes && entries.Count > 0, "外部资源清单不完整。");
        var paths = new List<(string Source, string Target, string Relative)>();
        var locks = new List<SafeFileHandle>();
        try
        {
            foreach (var f in entries)
            {
                work.Token.ThrowIfCancellationRequested();
                var source = files.Linked(schema, b, f);
                var target = files.Client(worldId, f);
                Disk.NoLinks(target);
                Require(File.Exists(source), "原游戏资源已移动或删除，请重新定位游戏目录：" + f.Path);
                var handle = File.OpenHandle(source, FileMode.Open, FileAccess.Read, FileShare.Read);
                locks.Add(handle);
                files.Check(schema, b, f, source);
                var present = File.Exists(target);
                Require(GetFileInformationByHandle(handle, out var info) && info.Links == (present ? 2u : 1u)
                    && (!present || SameFile(source, target)), "资源已有其他链接或同名文件，已停止启动：" + f.Path);
                if (!present) paths.Add((source, target, f.Path));
            }
            foreach (var (source, target, rel) in paths)
            {
                work.Token.ThrowIfCancellationRequested();
                Directory.CreateDirectory(GetDirectoryName(target)!);
                int code = SharedAssets.LinkExternal(source, target);
                if (code != 0) throw new HubError(LinkFailure(rel, code));
                Require(SameFile(source, target), "链接后的文件与原资源不一致，已停止启动。文件：" + rel);
            }
            ReleaseLocks();
            linkedLocks.AddRange(locks);
            locks.Clear();
        }
        finally { foreach (var h in locks) h.Dispose(); }
    }

    internal void Detach(string worldId, ClientBase b, int schema)
    {
        ReleaseLocks();
        foreach (var f in files.Shared(b.Id))
        {
            var actual = files.Client(worldId, f);
            Disk.NoLinks(actual);
            if (!File.Exists(actual)) continue;
            var source = files.Linked(schema, b, f);
            if (File.Exists(source) && SameFile(source, actual))
                File.Delete(actual);
            else
            {
                // After an interrupted session an updater may have replaced the
                // original. Preserve the last copy rather than deleting by name.
                var keep = Disk.Child(Combine(files.Root, "recovery", NewId()), f.Path);
                Disk.NoLinks(keep);
                Directory.CreateDirectory(GetDirectoryName(keep)!);
                File.Move(actual, keep);
            }
        }
    }
}

public sealed partial class Vault
{
    public bool HoldingLinks => externalLinks.HoldingLinks;

    private void CheckAsset(ClientBase b, FileRecord f, string path) => assetFiles.Check(State.Schema, b, f, path);

    internal FileRecord ReferenceAsset(string source, SteamDepot.Entry entry, Work work, long offset, long total) =>
        externalLinks.ReferenceAsset(source, entry, work, offset, total);

    internal (long Bytes, string Reason) LinkOffer(string root, List<SteamDepot.Entry> entries, Work work)
    {
        if (State.Schema < 2) return (0, "请先在存储空间中整理旧版资源。");
        if (!assetFiles.SameNtfs(root)) return (0, "游戏和资料库需在同一个 NTFS 卷上。可在设置中更改资料库位置。");
        if (entries.Count == 0) return (0, "此版本没有符合条件的大型资源。");
        // A readable file on the same volume can still reject CreateHardLink.
        // Probe in staging only, never in the game or an existing environment.
        using var stage = new Stage(this);
        return externalLinks.Probe(stage.Path, root, entries, work);
    }

    public ClientBase Relink(string id, string path, Work work)
    {
        var b = State.Base(id);
        Require(b.Linked, "这份游戏文件使用独立托管。");
        ReturnAssets();
        var scan = Scan(path, false, null, work);
        Require(scan.Verdict == "package" && scan.Build == b.Build,
            "请选择同盘、同版本的游戏目录。");
        Require(scan.LinkableBytes > 0, scan.LinkReason);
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
