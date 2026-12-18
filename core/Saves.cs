namespace Rf4Hub;

public sealed partial class Vault
{
    private static string SaveStamp(string world)
    {
        var root = Combine(world, "server", "data");
        if (!Directory.Exists(root))
            return "";
        return Disk.Digest(Disk.Files(root).Select(file => new FileRecord(Disk.Rel(root, file), 0,
            File.GetLastWriteTimeUtc(file).Ticks + ":" + new FileInfo(file).Length)));
    }
    public bool HasSave(string id) => File.Exists(Configuration.Db(WorldPath(id)));
    private static bool IsBackupDirectory(string name) => name is ".snapshots" or ".backups" or "backups" or "snapshots";
    private static bool SkipBackupDir(string path) => Directory.Exists(path) && IsBackupDirectory(GetFileName(path));
    private static List<FileRecord> CopyStopped(string root, string dest, Work work, string? bindings = null)
    {
        var db = Combine(root, "rf4server.db");
        Require(File.Exists(db), "尚未生成存档，完成首次游戏后再试。");
        Disk.NoLinks(db);
        // Keep all source files open with writes denied throughout the copy,
        // including WAL, so another process cannot change the backup halfway.
        var files = Disk.Files(root, SkipBackupDir).Order(StringComparer.Ordinal).ToArray();
        Require(!Path.Exists(Combine(root, ReservedBindings)), "进度目录中存在与备份保留文件同名的内容。");
        Require(files.Length is > 0 and <= 3000, "进度目录的文件数量异常。");
        var locks = new List<FileStream>();
        try
        {
            if (bindings != null && File.Exists(bindings))
                locks.Add(File.Open(bindings, FileMode.Open, FileAccess.Read, FileShare.Read));
            foreach (string path in files)
            {
                work.Token.ThrowIfCancellationRequested();
                locks.Add(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read));
            }
            using (var input = File.OpenRead(db))
            {
                Span<byte> header = stackalloc byte[16];
                Require(input.Read(header) == 16 && header.SequenceEqual("SQLite format 3\0"u8), "存档数据库格式不正确。");
            }
            var entries = Disk.CopyTree(root, dest, work, "复制玩家进度", SkipBackupDir);
            if (bindings != null && File.Exists(bindings))
                entries.Add(Disk.Transfer(bindings, Combine(dest, ReservedBindings), ReservedBindings, work, "备份物品编号"));
            Require(files.SequenceEqual(Disk.Files(root, SkipBackupDir).Order(StringComparer.Ordinal)),
                "进度目录在复制期间有变化，请完全退出后重试。");
            VerifyFiles(dest, entries, work, "验证进度副本");
            return entries;
        }
        catch (IOException) { throw new HubError("进度文件被占用或磁盘写入失败。请先在控制中心完整停止对应服务，再重试。"); }
        finally { foreach (var stream in locks) stream.Dispose(); }
    }
    private List<FileRecord> CopyProgress(string id, string dest, Work work)
    {
        EnsureOffline(id);
        var root = WorldPath(id);
        CheckDataRoot(Combine(root, "server"));
        return CopyStopped(Combine(root, "server", "data"), dest, work, WorldBindings(root, State.World(id).Setup));
    }
    internal static void CheckDataRoot(string server)
    {
        var config = Configuration.Load(Combine(server, "config.yaml"));
        string db = Configuration.Get(config, "sqlite", "path");
        Require(CI.Equals(Disk.Canonical(GetFullPath(db, server)), Combine(server, "data", "rf4server.db")),
            "存档使用自定义路径，请在 RF4 Hub 中确认并迁移到标准目录。");
    }
    private void ImportProgress(string external, string dest, Work work)
    {
        var source = State.Externals.Find(e => e.Id == external)?.Check.RootServer;
        Require(!string.IsNullOrEmpty(source), "请先登记现有服务端。");
        var server = Disk.Input(source);
        EnsurePathIdle(server);
        var state = InspectServer(server, work);
        Require(!state.Enhanced, "带服务端扩展的外部存档需先确认原有依赖。");
        CheckDataRoot(server);
        Require(!Directory.Exists(Combine(server, "ofcm-mods")), "带服务端扩展的外部存档需先确认原有依赖。");
        var data = Combine(server, "data");
        Require(Disk.Files(data, SkipBackupDir).All(f => GetFileName(f) is "rf4server.db" or
            "rf4server.db-wal" or "rf4server.db-shm" or "rf4server.db-journal" or "gateway_ip_uids.json"),
            "外部数据目录含未识别文件，请先用社区控制中心备份。");
        CopyStopped(data, dest, work);
    }
    public SavePoint Backup(string id, Work work)
    {
        var world = State.World(id);
        EnsureOffline(id);
        var server = Combine(WorldPath(id), "server");
        CheckDataRoot(server);
        return SaveStandard(world, Combine(server, "data"), work);
    }
    private SavePoint SaveStandard(World world, string data, Work work)
    {
        var id = world.Id;
        using var stage = new Stage(this);
        var entries = CopyStopped(data, Combine(stage.Path, "data"), work, WorldBindings(WorldPath(id), world.Setup));
        var item = new SavePoint(NewId(), id, world.Name, world.Setup, Now(), Disk.Digest(entries), entries.Sum(f => f.Bytes), entries.Count);
        Disk.Write(Combine(stage.Path, "index.json"), entries);
        work.Token.ThrowIfCancellationRequested();
        Directory.Move(stage.Path, Location("saves", item.Id));
        State.Backups.Add(item);
        Commit("备份存档", world.Name, id);
        return item;
    }
    private void RestoreProgress(string backup, string target, Setup setup, Work work)
    {
        var b = State.Backups.Single(s => s.Id == backup);
        Require(JsonSerializer.Serialize(b.Setup, Disk.Json) == JsonSerializer.Serialize(setup, Disk.Json),
            "请按备份原有组合创建恢复副本。");
        var entries = Index("saves", backup);
        Require(Disk.Digest(entries) == b.Digest && entries.Count == b.Count, "备份索引校验失败。");
        long offset = 0;
        foreach (var item in entries)
        {
            var f = Disk.Transfer(Disk.Child(SavePath(backup), item.Path), Disk.Child(target, item.Path),
                item.Path, work, "还原进度到新档", offset, b.Bytes);
            Require(f.Sha256 == item.Sha256, "备份内容已改变，停止恢复：" + item.Path);
            offset += item.Bytes;
        }
        VerifyFiles(target, entries, work, "核对还原结果");
    }
    public static void VerifyFiles(string root, List<FileRecord> entries, Work work, string stage, Func<FileRecord, string>? resolve = null)
    {
        long total = entries.Sum(x => x.Bytes), n = 0;
        foreach (var entry in entries)
        {
            var file = resolve?.Invoke(entry) ?? Disk.Child(root, entry.Path);
            Require(File.Exists(file) && new FileInfo(file).Length == entry.Bytes &&
                Disk.Transfer(file, null, entry.Path, work, stage, n, total).Sha256 == entry.Sha256,
                "文件缺失或内容发生变化：" + entry.Path);
            n += entry.Bytes;
        }
    }
    public void CheckBackup(string backup, Work work)
    {
        var entries = Index("saves", backup);
        Require(Disk.Digest(entries) == State.Backups.Single(b => b.Id == backup).Digest, "存档索引异常。");
        VerifyFiles(SavePath(backup), entries, work, "检查进度备份");
        Commit("校验备份", "所列文件一致");
    }
}
