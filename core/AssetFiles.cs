namespace Rf4Hub;

// Only stable paths and read-only queries live for the lifetime of the library.
// The caller supplies the current schema and borrower after each reload.
internal sealed class AssetFiles(string root, Func<string, string> basePath, Func<string, string> worldPath,
    Func<string, IReadOnlyList<FileRecord>> index)
{
    internal string Root { get; } = root;
    internal IEnumerable<FileRecord> Shared(string id) => index(id).Where(f => f.Shared);
    internal string Base(string id, FileRecord f) => Disk.Child(basePath(id), f.Path);
    internal string Client(string id, FileRecord f) => Disk.Child(Combine(worldPath(id), "client"), f.Path);

    internal string Pool(FileRecord f)
    {
        Require(f.Shared && SharedAssets.Eligible(f.Path, f.Bytes) && f.Sha256.Length == 64 && f.Sha256.All(Uri.IsHexDigit),
            "共享清单包含不受支持的条目。");
        return Disk.Child(Combine(Root, "resources", f.Sha256), f.Path);
    }

    internal bool SameNtfs(string directory)
    {
        var drive = GetPathRoot(Root)!;
        return OperatingSystem.IsWindows() && CI.Equals(GetPathRoot(directory), drive)
            && new DriveInfo(drive).DriveFormat == "NTFS";
    }

    internal string Linked(int schema, ClientBase b, FileRecord f)
    {
        Require(b.Linked && schema == 3 && b.Channel == Standalone.Channel && b.Proof == "package" &&
            f.Shared && SharedAssets.Eligible(f.Path, f.Bytes), "外部资源记录无效。");
        Require(IsPathFullyQualified(b.Source) && SameNtfs(b.Source) && !Disk.Inside(Root, b.Source) &&
            !Disk.Inside(b.Source, Root) && !CI.Equals(b.Source, Root), "请在游戏文件详情中重新选择同一 NTFS 盘上的游戏目录。");
        var path = Disk.Child(b.Source, f.Path);
        Disk.NoLinks(path);
        return path;
    }

    internal void Check(int schema, ClientBase b, FileRecord f, string path)
    {
        if (!b.Linked)
        {
            SharedAssets.RequireProtected(path, f);
            return;
        }
        var info = new FileInfo(path);
        Require(CI.Equals(Linked(schema, b, f), path) && info.Exists && info.Length == f.Bytes &&
            (info.LastWriteTimeUtc.Ticks == f.VerifiedWrite || Disk.Sha(path) == f.Sha256),
            "原游戏资源缺失或已更新：" + f.Path + "。请在「游戏文件 → 详情」重新定位同一版本。");
    }
}
