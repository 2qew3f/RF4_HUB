using System.Diagnostics;
using static Rf4Hub.ItemBindings;

namespace Rf4Hub;

public record TransferRequest(string Source, string Backup, string Target, string Mode, string Name,
    string FromUid = "", string ToUid = "", bool Money = false)
{
    public bool Overwrite => Mode != "copy";
    public bool IsSql => Mode == "sql";
}
public record TransferPreview(string Stamp, int Players, int Accounts, int Tables, int Removed, int TargetPlayers,
    long Bytes, long Additional, bool HasMap, bool Upgrade, bool KeepOverlay, bool HasTarget, int Skipped,
    long BackupBytes, long ReplacedBytes, long ClientBytes, long ServerBytes, long ModBytes,
    PlayerChoice? From = null, PlayerChoice? To = null);
public record TransferResult(string Id, string Name, string? BackupId, int Players);

public sealed partial class Vault
{
    private const string MainDb = "rf4server.db", IdentityMap = "gateway_ip_uids.json";
    private static readonly string[] SaveFiles = [MainDb, MainDb + "-wal", MainDb + "-shm", MainDb + "-journal", IdentityMap];
    private static readonly string[] OverlayTables = [
        "ofcm_schema_migrations", "gw_ofcm_binding", "ofcm_content_pack", "ofcm_mod_install",
        "ofcm_mod_state", "ofcm_player_mod_state", "ofcm_item_definition", "ofcm_player_item_numeric",
        "ofcm_item_origin", "ofcm_content_definition", "ofcm_map_poi", "ofcm_shop", "ofcm_hook_status",
        "ofcm_fish_definition", "ofcm_map_fish_roster"
    ];

    private static Version ReleaseVersion(Package p)
    {
        Require(Version.TryParse(p.Version.Split('+')[0].TrimStart('v'), out var v),
            "无法识别服务端版本，不能判断升级方向。");
        return v;
    }

    private bool SameServerMods(Setup a, Setup b)
    {
        string[] List(Setup s) => s.Mods.Where(m => m.Enabled && State.Package(m.PackageId).Mod?.Server == true)
            .Select(m => State.Package(m.PackageId).Digest).Order(StringComparer.Ordinal).ToArray();
        return List(a).SequenceEqual(List(b));
    }

    // Only known overlay-owned tables may be removed. Do not amputate an inventory or a rig.
    private static int StripOverlay(SaveDatabase db, HashSet<string> tables)
    {
        var overlay = OverlayTables.Where(tables.Contains).ToList();
        if (overlay.Count == 0) return 0;
        bool Used(string table, string from) => tables.Contains(table) &&
            db.One("SELECT 1 FROM " + from + " LIMIT 1") == "1";
        Require(LiveContent(db, tables).Count == 0,
            "存档仍有关联的 MOD 物品。请使用相同服务端 MOD 的增强环境，或先在原环境处理这些物品。");
        Require(!Used("ofcm_fish_definition", "catch_log JOIN ofcm_fish_definition USING(fish_key)")
            && !Used("ofcm_fish_definition", "catch_seen JOIN ofcm_fish_definition USING(fish_key)")
            && !Used("ofcm_fish_definition", "keepnet_items k JOIN ofcm_fish_definition f ON k.species=f.fish_key"),
            "鱼获或鱼护仍引用 MOD 鱼种，请使用相同服务端 MOD 的增强环境。");
        db.Run("PRAGMA foreign_keys=OFF");
        db.Run("BEGIN IMMEDIATE");
        foreach (var name in overlay) db.Run("DROP TABLE " + name);
        db.Run("COMMIT");
        db.Run("PRAGMA foreign_keys=ON");
        return overlay.Count;
    }

    // Use the indexed Hub package, never a binary or configuration supplied with a save.
    private void TrialSeed(Package target, string folder, Work work)
    {
        Require(target is { Kind: "server", Source: "OpenFisherCommunity" } || PinnedBuild(target) ||
            (target.Kind == "server" && State.Releases.Any(r => r.Tag == target.Version && r.GameVersion == target.GameVersion &&
                (target.Source == "core:" + r.Sha256 && r.CoreCommit != null || target.Source == "offline" && ResourcePin?.Matches(r) == true))) ||
            KnownPair(target) ||
            (target.Kind == "enhanced" && Builds().Any(r => r.Commit == target.Source && r.Simulator == SimulatorPin &&
                target.GameVersion == r.Game && target.Version == r.ServerVersion && r.Stock == EnhancedSourceVersion)), "请使用 Hub 收录的社区服务端或本机构建的增强版。");
        var index = Index("packages", target.Id);
        Require(Disk.Digest(index) == target.Digest, "目标服务端清单已变化。");
        foreach (var rel in new[] { "bin/seed.exe", "server_data/static.sqlite3" })
        {
            var entry = index.SingleOrDefault(f => CI.Equals(f.Path, rel));
            Require(entry != null && Disk.Transfer(Disk.Child(PackagePath(target.Id), rel),
                Disk.Child(folder, rel), rel, work, "校验目标服务端").Sha256 == entry.Sha256, "目标服务端组件缺失或已变化：" + rel);
        }
        File.WriteAllText(Combine(folder, "config.yaml"), "sqlite:\n  path: data/rf4server.db\n  static_path: server_data/static.sqlite3\n");
        var start = new ProcessStartInfo(Combine(folder, "bin", "seed.exe"))
        {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true
        };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("RF4_", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(key);
        work.Report("在临时副本上执行目标版本的数据库初始化");
        using var child = Process.Start(start) ?? throw new HubError("目标版本的初始化工具未能启动。");
        child.BeginOutputReadLine();
        child.BeginErrorReadLine();
        try
        {
            var timer = Stopwatch.StartNew();
            while (!child.WaitForExit(150))
            {
                work.Token.ThrowIfCancellationRequested();
                Require(timer.Elapsed < TimeSpan.FromMinutes(2), "初始化超时，请检查目标版本。");
            }
            Require(child.ExitCode == 0, "目标服务端无法初始化这份存档，请检查版本或未识别的扩展表。");
        }
        finally
        {
            if (!child.HasExited) { child.Kill(true); child.WaitForExit(); }
        }
    }

    // Pinned OFCM creates its overlay at game-server startup. Its stock seed only understands
    // base tables. Check those separately; never rebuild or re-serialize private MOD data.
    private void CheckEnhancedCopy(string path, string folder, Package target, Work work)
    {
        var preserved = Combine(folder, "enhanced.db");
        File.Copy(path, preserved);
        List<string> schema;
        using (var db = new SaveDatabase(path))
        {
            var tables = db.Tables();
            db.Run("PRAGMA foreign_keys=OFF");
            foreach (var name in OverlayTables.Where(tables.Contains)) db.Run("DROP TABLE " + name);
            db.Validate();
            schema = db.Rows("SELECT version FROM schema_migrations ORDER BY version");
        }
        TrialSeed(target, folder, work);
        using (var db = new SaveDatabase(path))
        {
            db.Validate();
            Require(schema.SequenceEqual(db.Rows("SELECT version FROM schema_migrations ORDER BY version")),
                "增强存档需要先在原环境执行升级。");
        }
        File.Move(preserved, path, true);
    }

    private sealed record Identities(List<string> Players, List<string> Accounts, int Items)
    {
        public static Identities Read(SaveDatabase db) => new(
            db.Rows("SELECT uid FROM profile ORDER BY uid"),
            db.Tables().Contains("gw_account")
                ? db.Rows("SELECT userid || ':' || username FROM gw_account ORDER BY userid") : [],
            db.Count("item"));

        public void Verify(Identities after)
        {
            Require(!Players.Except(after.Players).Any() && Accounts.SequenceEqual(after.Accounts) && Items <= after.Items,
                "试迁移后玩家、登录账号关联或物品数量异常，已中止。");
        }
    }

    private static string Fingerprint(object value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, Disk.Json)));

    private TransferPreview PrepareTransfer(TransferRequest request, Stage stage, Work work, out string previous)
    {
        var dst = State.World(request.Target);
        Require(request.Mode is "sql" or "copy" or "replace", "请选择迁移方式。");
        var point = request.Backup.Length == 0 ? null : State.Backups.SingleOrDefault(x => x.Id == request.Backup)
            ?? throw new HubError("所选备份不存在。");
        var src = point?.Setup ?? State.World(request.Source).Setup;
        Require((point == null || point.WorldId == request.Source) && request.Source != dst.Id, "请选择两个不同的环境。");
        Require(!dst.Archived && dst.Problem == null && !State.Pending.Any(x => x.WorldId == dst.Id),
            "目标环境已归档、异常或有待应用的修改，请先处理。");
        if (point == null || State.Worlds.Any(x => x.Id == request.Source)) EnsureOffline(request.Source);
        EnsureOffline(dst.Id);
        Configuration.CheckDataRoot(Combine(WorldPath(dst.Id), "server"));
        var from = State.Package(src.ServerId);
        var to = State.Package(dst.Setup.ServerId);
        Require(State.Base(src.BaseId).Version == State.Base(dst.Setup.BaseId).Version,
            "两端游戏版本不同，暂不支持跨游戏版本迁移。");
        var version = ReleaseVersion(from);
        var nextVersion = ReleaseVersion(to);
        Require(version <= nextVersion, "不支持将较新的服务端存档降级，请选择相同或更高版本。");
        var plan = CheckPlan(dst.Setup, request.Overwrite ? dst.Id : null);
        if (!request.Overwrite) Unique(request.Name);
        var source = Combine(stage.Path, "input");
        string digest;
        if (point == null) digest = Disk.Digest(CopyProgress(request.Source, source, work));
        else
        {
            RestoreProgress(point.Id, source, point.Setup, work);
            digest = point.Digest;
        }

        var existing = HasSave(dst.Id);
        var destData = Combine(WorldPath(dst.Id), "server", "data");
        previous = "";
        int previousPlayers = 0;
        long backupSize = 0, replaced = 0;
        var prior = Combine(stage.Path, "previous");
        if (existing)
        {
            var entries = CopyProgress(dst.Id, prior, work);
            previous = Disk.Digest(entries);
            if (request.Overwrite)
            {
                backupSize = entries.Sum(f => f.Bytes);
                replaced = entries.Where(f => (SaveFiles.Contains(f.Path) && (!request.IsSql || f.Path != IdentityMap))
                    || (!request.IsSql && f.Path == ReservedBindings))
                    .Sum(f => f.Bytes);
            }
            using var old = new SaveDatabase(Combine(prior, MainDb));
            previousPlayers = old.Count("profile");
        }
        else if (request.Overwrite && Directory.Exists(destData))
            Require(!Disk.Files(destData, SkipBackupDir).Any(), "目标数据目录已有文件但缺少主库，请改用创建副本。");

        var stamp = Fingerprint(new { request, src, dst, digest, previous, SourceHash = from.Digest, TargetHash = to.Digest });
        var ready = Combine(stage.Path, "new", "server", "data");
        Directory.CreateDirectory(ready);
        if (request.IsSql)
        {
            Require(existing, "请先在目标环境创建角色。");
            Disk.Space(Root, backupSize * 2);
            work.Report("在临时数据库迁入角色进度");
            var dbPath = Combine(prior, MainDb);
            var (origin, destination, touched) = CopyPlayer(Combine(source, MainDb), dbPath, request);
            var size = new FileInfo(dbPath).Length;
            File.Move(dbPath, Combine(ready, MainDb));
            return new(stamp, 1, 0, touched, 0, previousPlayers, size, size + backupSize - replaced,
                false, false, false, true, 0, backupSize, replaced, 0, 0, 0, origin, destination);
        }
        var folder = Combine(stage.Path, "trial");
        var data = Combine(folder, "data");
        Directory.CreateDirectory(data);
        var skipped = Disk.Files(source).Count(f => Disk.Rel(source, f) != ReservedBindings && !SaveFiles.Contains(Disk.Rel(source, f)));
        foreach (var name in SaveFiles)
        {
            var file = Combine(source, name);
            if (File.Exists(file) && name != MainDb + "-shm") File.Move(file, Combine(data, name));
        }
        var map = Combine(data, IdentityMap);
        if (File.Exists(map))
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(map));
            Require(document.RootElement.ValueKind == JsonValueKind.Object, "旧版玩家身份映射格式异常。");
        }
        var path = Combine(data, MainDb);
        Disk.Space(Root, plan.Temporary + backupSize + to.Bytes + new FileInfo(path).Length * 2);
        var retain = to.Kind == "enhanced" && from.Digest == to.Digest && SameServerMods(src, dst.Setup);
        int removed;
        Identities before;
        work.Report("合并存档日志并核验玩家关联");
        using (var db = new SaveDatabase(path))
        {
            var tables = db.Tables();
            Require(tables.IsSupersetOf(["profile","item","schema_migrations","skill","rig"]), "无法识别这份 RF4 存档。");
            db.Validate();
            before = Identities.Read(db);
            removed = retain ? 0 : StripOverlay(db, tables);
            foreach (var name in new[] { "gw_token", "gw_handoff", "gw_ofcm_binding" })
                if (tables.Contains(name) && (name != "gw_ofcm_binding" || retain)) db.Run("DELETE FROM " + name);
        }
        if (retain) CheckEnhancedCopy(path, folder, to, work);
        else TrialSeed(to, folder, work);
        int count;
        using (var db = new SaveDatabase(path))
        {
            db.Validate();
            before.Verify(Identities.Read(db));
            var tables = db.Tables();
            Require(to.Kind == "enhanced" || !tables.Overlaps(OverlayTables), "纯净版仍有增强数据残留。");
            count = tables.Count;
        }
        Require(!File.Exists(path + "-wal") && !File.Exists(path + "-journal"), "存档日志尚未合并。");
        bool mapped = File.Exists(map);
        File.Move(path, Combine(ready, MainDb));
        if (mapped) File.Move(map, Combine(ready, IdentityMap));
        var bindings = Combine(source, ReservedBindings);
        if (File.Exists(bindings))
        {
            ReadBindings(bindings);
            File.Move(bindings, Combine(ready, ReservedBindings));
        }
        var bytes = Disk.Files(ready).Sum(f => new FileInfo(f).Length);
        var game = State.Base(dst.Setup.BaseId);
        var client = request.Overwrite ? 0 : game.Bytes - game.SharedBytes;
        var server = request.Overwrite ? 0 : to.Bytes;
        return new(stamp, before.Players.Count, before.Accounts.Count, count, removed, previousPlayers,
            bytes, bytes + backupSize + plan.Additional - replaced, mapped, version < nextVersion, retain, existing, skipped,
            backupSize, replaced, client, server, plan.Additional - client - server);
    }

    public TransferPreview PreviewTransfer(TransferRequest request, Work work)
    {
        using var stage = new Stage(this);
        return PrepareTransfer(request, stage, work, out _);
    }

    public TransferResult ApplyTransfer(TransferRequest request, string stamp, string confirmation, Work work)
    {
        var dst = State.World(request.Target);
        Require(!request.Overwrite || confirmation == dst.Name, "请准确输入要覆盖的目标环境名称。");
        using var stage = new Stage(this);
        var preview = PrepareTransfer(request, stage, work, out var previous);
        Require(stamp == preview.Stamp, "存档或环境已变化，请重新检查兼容性。");
        var data = Combine(stage.Path, "new", "server", "data");
        // Whole-save replacement changes the client allocator as one journal entry.
        // Per-character SQL transfers retain the target equipment and allocator.
        if (request.Overwrite && !request.IsSql)
            UnpackBindings(data, Combine(stage.Path, "new"), dst.Setup);
        var expected = Disk.Files(data).Select(f => new FileRecord(GetFileName(f), new FileInfo(f).Length, Disk.Sha(f))).ToList();
        work.Report("核对即将写入的存档");
        if (!request.Overwrite)
        {
            var created = CreateCore(request.Name, dst.Cover, dst.Setup, work, stagedProgress: folder =>
            {
                foreach (var file in expected) File.Move(Combine(data, file.Path), Combine(folder, file.Path));
                VerifyFiles(folder, expected, work, "验证新环境的整服存档");
            });
            return new(created.Id, created.Name, null, preview.Players);
        }

        var root = WorldPath(dst.Id);
        var dest = Combine(root, "server", "data");
        var prior = SaveStamp(root);
        var backup = preview.HasTarget ? Backup(dst.Id, work) : null;
        Require((backup?.Digest ?? "") == previous && HasSave(dst.Id) == preview.HasTarget,
            "目标进度在备份期间发生变化，已取消覆盖。");
        var entries = SaveFiles.Where(n => !request.IsSql || n != IdentityMap).Where(n => File.Exists(Combine(dest, n)) || File.Exists(Combine(data, n)))
            .Select(n => "server/data/" + n).ToList();
        if (!request.IsSql && (File.Exists(WorldBindings(root, dst.Setup)) ||
            File.Exists(Disk.Child(Combine(stage.Path, "new"), BindingPath(dst.Setup)))))
            entries.Add(BindingPath(dst.Setup));
        var snap = new Snapshot(NewId(), dst.Id, dst.Name, dst.Setup, Now(), "迁移前的搭配", prior);
        EnsureOffline(dst.Id);
        Require(prior == SaveStamp(root), "目标数据已变化，请重新检查。");
        work.Token.ThrowIfCancellationRequested();
        Swap(stage, snap, [..entries], () =>
        {
            VerifyFiles(dest, expected, work, "验证整服存档");
            work.Token.ThrowIfCancellationRequested();
            Commit(request.IsSql ? "按角色迁入进度" : "整服迁移覆盖进度", dst.Name + " · " + preview.Players + " 个角色", dst.Id);
        });
        return new(dst.Id, dst.Name, backup?.Id, preview.Players);
    }
}
