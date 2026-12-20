using System.Text.RegularExpressions;
namespace Rf4Hub;

public sealed partial class Vault
{
    private static readonly string[] MovableExtras = ["BepInEx", "doorstop_config.ini", "winhttp.dll", "Mods/OFCM",
        "rf4_x64_Data/il2cpp_data/Metadata/global-metadata.dat"];
    private static readonly string[] LoaderTraces = [..MovableExtras, "rf4_ext.dll", "version.dll"];
    private static string ReferenceRoot => Combine(Catalog, "clients", "steam-win64");
    private static IEnumerable<ClientReference> References() => Directory.EnumerateFiles(ReferenceRoot, "*-*.json")
        .Where(f => GetFileName(f) != "depot-lock.json").Select(f => Disk.Read<ClientReference>(f))
        .Concat(Standalone.References());
    private static DepotLock? Proof(ClientReference reference) => reference.Platform == Standalone.Channel ? null :
        Disk.Read<DepotLock[]>(Combine(ReferenceRoot, "depot-lock.json"))
            .SingleOrDefault(x => x.BuildId == reference.BuildId && x.DepotManifestId == reference.DepotManifestId);
    private static ClientReference Ref(string build) => References().FirstOrDefault(x => x.BuildId == build)
        ?? throw new HubError("此客户端构建没有可用参考。");
    private static string Source(string root, bool backup, string rel)
    {
        var path = Disk.Child(root, rel);
        if (backup)
        {
            var old = Disk.Child(Combine(root, "_official_backup"), rel);
            if (File.Exists(old))
                path = old;
        }
        Disk.NoLinks(path);
        return path;
    }
    public ScanResult Scan(string game, bool backup, string? manifest, Work work, string? server = null)
    {
        ServerInspection? service = null;
        if (!string.IsNullOrWhiteSpace(server))
        {
            server = Disk.Input(server);
            service = InspectServer(server, work);
        }
        if (string.IsNullOrWhiteSpace(game) && service != null)
            return new("", "", "", "", "", "server", [], [], "", false, 0, 0, server, service);
        var root = Disk.Input(game);
        Require(Directory.Exists(root) && !Disk.Inside(Root, root) && !Disk.Inside(root, Root) && !CI.Equals(root, Root),
            "请选择资料库外的游戏根目录。");
        var checks = new List<Finding>();
        // Only the active root matters. An archived DLL is not installed.
        bool removeSteamApi = Directory.EnumerateFiles(root).Any(f => CI.Equals(GetFileName(f), "steam_api64.dll"));
        var extras = LoaderTraces.Where(f => Path.Exists(Disk.Child(root, f))).ToList();
        if (backup)
        {
            var originals = Disk.Child(root, "_official_backup");
            Disk.NoLinks(originals);
            Require(Directory.Exists(originals), "未找到替换前的备份目录。");
            // Hub extras never replace originals. Keep normal package detection.
            var archived = Directory.EnumerateFileSystemEntries(originals).ToArray();
            if (archived.Length > 0 && archived.All(p => Directory.Exists(p) &&
                GetFileName(p).StartsWith("Hub-Extras-", StringComparison.OrdinalIgnoreCase) &&
                Guid.TryParseExact(GetFileName(p)["Hub-Extras-".Length..], "N", out _)))
                backup = false;
            extras.AddRange(LoaderTraces.Where(f => Path.Exists(Disk.Child(Combine(root, "_official_backup"), f)))
                .Select(x => "_official_backup/" + x));
        }
        var version = "";
        var package = Source(root, backup, "package.conf");
        if (File.Exists(package) && new FileInfo(package).Length < 1048576)
            version = Regex.Match(File.ReadAllText(package), @"\b4\.\d+\.\d{4,6}\b").Value;
        var acf = GetFullPath(Combine(root, "..", "..", "appmanifest_766570.acf"));
        string build = "";
        if (File.Exists(acf) && new FileInfo(acf).Length < 1024 * 1024 && CI.Equals(GetFileName(root), "RussianFishing4"))
        {
            Disk.NoLinks(acf);
            build = Regex.Match(File.ReadAllText(acf), "\"buildid\"\\s+\"(\\d+)\"").Groups[1].Value;
        }
        var steam = backup || build.Length > 0 || Directory.EnumerateFiles(root).Any(Standalone.SteamFile)
            || File.Exists(Combine(root, "rf4_diag", "rf4_diag.exe"));
        // Source is provenance, not a deployment layout. A pinned complete
        // game manifest takes precedence over distribution-specific extras.
        bool compatible = false;
        if (steam && !backup && File.Exists(package) && new FileInfo(package).Length < 1048576)
        {
            var manifestHash = Disk.Sha(package);
            var match = Standalone.References().SingleOrDefault(r => r.GameVersion == version &&
                r.Files.Any(f => f.Path == "package.conf" && f.Sha256 == manifestHash));
            if (match != null) { build = match.BuildId; compatible = true; }
        }
        var platform = steam && !compatible ? "steam-win64" : Standalone.Channel;
        var list = References().Where(r => r.Platform == platform && r.GameVersion == version && (build == "" || build == r.BuildId)).ToArray();
        if (list.Length != 1)
            return new(root, "", build, "", version, removeSteamApi ? "removeSteamApi" : "unknown", checks, extras, "", backup, 0, 0, server, service);
        var reference = list.Single();
        long offset = 0, sum = reference.Files.Sum(f => f.Bytes);
        foreach (var key in reference.Files)
        {
            work.Token.ThrowIfCancellationRequested();
            var file = Source(root, backup, key.Path);
            string state;
            try
            {
                if (!File.Exists(file))
                    state = "missing";
                else if (new FileInfo(file).Length != key.Bytes)
                    state = "size";
                else
                    state = Disk.Transfer(file, null, key.Path, work, "核对关键文件", offset, sum).Sha256 == key.Sha256 ? "match" : "hash";
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { state = "unreadable"; }
            checks.Add(new(key.Path, state, backup && Disk.Inside(Combine(root, "_official_backup"), file)));
            offset += key.Bytes;
        }
        if (platform == Standalone.Channel)
        {
            var status = removeSteamApi ? "removeSteamApi" : checks.Exists(c => c.State == "unreadable") ? "incomplete" :
                checks.Exists(c => c.State != "match") ? "different" : extras.Count > 0 ? "extra" : "package";
            var entries = status == "package" ? Standalone.Read(root, reference) : [];
            var (linkable, reason) = LinkOffer(root, entries, work);
            return new(root, platform, reference.BuildId, reference.Review, version, status, checks, extras, "", false,
                entries.Sum(x => x.Size), entries.Count, server, service, linkable, reason, steam);
        }
        var proof = Proof(reference);
        string depot = "";
        if (proof != null)
        {
            var located = SteamDepot.Locate(reference, manifest);
            if (located != null && new FileInfo(located).Length < 32 * 1024 * 1024 && Disk.Sha(located) == proof.CacheSha256)
                depot = located;
        }
        var verdict = removeSteamApi ? "removeSteamApi" : checks.Exists(c => c.State == "unreadable") ? "incomplete" :
            checks.Exists(c => c.State != "match") ? "different" : extras.Count > 0 ? "extra" :
            depot.Length > 0 ? "depot" : reference.Review == "reviewed" ? "reviewed" : "candidate";
        return new(root, reference.Platform, reference.BuildId, reference.Review, version, verdict, checks, extras, depot, backup,
            depot == "" ? 0 : proof!.Bytes, depot == "" ? 0 : proof!.FileCount, server, service);
    }
    // Keep MODs separate from legacy originals read by Source(..., backup: true).
    internal static ExtraBackupPlan? PlanExtraBackup(ScanResult scan)
    {
        if (scan.WithBackup || scan.Verdict is not ("extra" or "different") ||
            !File.Exists(Combine(scan.Directory, "rf4_x64.exe")) || !File.Exists(Combine(scan.Directory, "package.conf")))
            return null;
        var items = MovableExtras.Where(rel => scan.Extras.Contains(rel) && !scan.Checks.Any(c => CI.Equals(c.Path, rel))).ToArray();
        if (items.Length == 0) return null;
        var token = NewId();
        return new(token, Disk.Child(scan.Directory, "_official_backup/Hub-Extras-" + token), items);
    }

    internal ScanResult MoveExtras(ScanResult scan, Work work, Action<string, ExtraBackupPlan, Work>? elevate = null)
    {
        var plan = scan.ExtraBackup ?? throw new HubError("请重新检查目录。");
        var root = Disk.Input(scan.Directory);
        var current = Scan(root, false, scan.Depot, work, scan.RootServer);
        Require(!scan.WithBackup && scan.Build == current.Build && scan.Reference == current.Reference &&
            scan.Extras.SequenceEqual(current.Extras) && PlanExtraBackup(current) is { } fresh &&
            fresh.Items.SequenceEqual(plan.Items), "目录内容已变化，请重新检查后再试。");
        CloseExtraGame(root, work);
        EnsurePathIdle(root);
        if (scan.RootServer is { Length: > 0 } server) EnsurePathIdle(server);
        var backup = Disk.Child(root, "_official_backup/Hub-Extras-" + plan.Token);
        Disk.NoLinks(backup);
        Require(backup == plan.Destination && !Path.Exists(backup), "备份目录已存在，请重新检查目录。");
        ScanResult? result = null;
        bool finishing = false;
        try
        {
            MoveExtraFiles(root, plan, backup, work, () =>
            {
                finishing = true;
                result = Scan(root, false, scan.Depot, work, scan.RootServer);
                work.Token.ThrowIfCancellationRequested();
                Commit("移动客户端附加项", plan.Destination);
            });
        }
        catch (Exception e) when (!finishing && Denied(e) && elevate != null)
        {
            work.Token.ThrowIfCancellationRequested();
            var retry = Scan(root, false, scan.Depot, work, scan.RootServer);
            Require(retry.Build == scan.Build && retry.Reference == scan.Reference &&
                retry.Extras.SequenceEqual(scan.Extras) && PlanExtraBackup(retry) is { } next &&
                next.Items.SequenceEqual(plan.Items), "目录内容已变化，请重新检查后再试。");
            Require(!Path.Exists(plan.Destination), "备份位置已有内容，请重新检查目录。");
            elevate(root, plan, work);
            // The helper has committed. Always refresh the UI even if cancellation raced with UAC.
            Require(plan.Items.All(rel => !Path.Exists(Disk.Child(root, rel)) &&
                Path.Exists(Disk.Child(plan.Destination, rel))), "请检查本次备份目录：" + plan.Destination);
            result = Scan(root, false, scan.Depot, new Work(), scan.RootServer);
            Commit("移动客户端附加项", plan.Destination);
        }
        return result!;
    }

    private static void MoveExtraFiles(string root, ExtraBackupPlan plan, string backup, Work work, Action? finish)
    {
        var moves = plan.Items.Select(rel => (Rel: rel, Source: Disk.Child(root, rel), Target: Disk.Child(backup, rel))).ToArray();
        foreach (var move in moves)
        {
            work.Token.ThrowIfCancellationRequested();
            Disk.NoLinks(move.Source);
            var folder = move.Rel is "BepInEx" or "Mods/OFCM";
            Require(folder ? Directory.Exists(move.Source) : File.Exists(move.Source), "附加项类型异常，请检查目录。");
            if (folder)
                foreach (var _ in Disk.Files(move.Source)) work.Token.ThrowIfCancellationRequested();
        }

        int done = 0;
        var created = new List<string>();
        try
        {
            // Prepare every parent before moving the first item, including the metadata subfolders.
            foreach (var parent in moves.Select(m => GetDirectoryName(m.Target)!).Distinct(CI))
            {
                var path = parent;
                var parents = new Stack<string>();
                while (CI.Equals(path, backup) || Disk.Inside(backup, path))
                {
                    if (Directory.Exists(path)) break;
                    parents.Push(path);
                    path = GetDirectoryName(path)!;
                }
                while (parents.TryPop(out var next))
                {
                    Disk.NoLinks(next);
                    Require(!Path.Exists(next), "备份位置已变化，请重新检查。");
                    Directory.CreateDirectory(next);
                    created.Add(next);
                }
            }
            foreach (var move in moves)
            {
                work.Token.ThrowIfCancellationRequested();
                Disk.NoLinks(move.Source);
                Disk.NoLinks(move.Target);
                MoveExtra(move.Source, move.Target, work, true);
                done++;
                work.Report("移动客户端附加项", item: move.Rel);
            }
            work.Token.ThrowIfCancellationRequested();
            finish?.Invoke();
        }
        catch
        {
            var partial = false;
            while (done > 0)
            {
                var move = moves[--done];
                try
                {
                    Disk.NoLinks(move.Target);
                    Disk.NoLinks(move.Source);
                    MoveExtra(move.Target, move.Source, new Work(), false);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or HubError) { partial = true; }
            }
            if (partial) throw new HubError("部分附加项未能还原，请检查备份目录：" + backup);
            // Empty folders only. Never delete content created concurrently or a pre-existing backup.
            foreach (var path in created.AsEnumerable().Reverse())
            {
                try { Disk.NoLinks(path); Directory.Delete(path, false); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or HubError) { }
            }
            throw;
        }
    }

    private ServerInspection InspectServer(string server, Work work)
    {
        Require(Directory.Exists(server) && !Disk.Inside(Root, server) && !Disk.Inside(server, Root) && !CI.Equals(server, Root),
            "请选择资料库外的本地服务端目录。");
        var bin = Combine(server, "bin");
        var mods = Combine(server, "ofcm-mods");
        foreach (var path in new[] { bin, mods, Combine(server, "data") })
            Disk.NoLinks(path);
        var launcher = File.Exists(Combine(bin, "launcher.exe"));
        var hasData = File.Exists(Combine(server, "data", "rf4server.db"));
        Require(launcher || hasData || File.Exists(Combine(server, "config.yaml")), "未找到本地服务端，请选择包含 config.yaml 的目录。");
        bool standard = false;
        try
        {
            CheckDataRoot(server);
            standard = true;
        }
        catch (Exception ex) when (ex is HubError or IOException or YamlDotNet.Core.YamlException) { }
        var version = "";
        var exe = Combine(bin, "gameserver.exe");
        if (File.Exists(exe))
        {
            var hash = Disk.Transfer(exe, null, "gameserver.exe", work, "识别服务端").Sha256;
            version = State.Packages.FirstOrDefault(p => p.Kind is "server" or "enhanced" &&
                Index("packages", p.Id).Any(x => x.Path == "bin/gameserver.exe" && x.Sha256 == hash))?.Version ?? "";
        }
        var count = Directory.Exists(mods) ? Directory.EnumerateDirectories(mods).Count() : 0;
        return new(version, launcher, hasData, standard, Directory.Exists(mods) || version.Contains('+'), count);
    }
    public External Register(ScanResult scan, string name)
    {
        var ext = new External(NewId(), Title(name), scan, Now());
        State.Externals.RemoveAll(e => CI.Equals(e.Check.Directory, scan.Directory) && e.Check.RootServer == scan.RootServer);
        State.Externals.Add(ext);
        Commit("登记外部目录", ext.Name);
        return ext;
    }
    public void Forget(string id)
    {
        Require(State.Externals.RemoveAll(x => x.Id == id) == 1, "登记记录不存在。");
        Commit("移除登记", "外部文件保留");
    }

    public ClientBase ImportBase(ScanResult request, Work work, bool linked = false)
    {
        var scan = Scan(request.Directory, request.WithBackup, request.Depot, work);
        Require(scan.Verdict != "removeSteamApi", "请删除游戏根目录中的 steam_api64.dll，然后重新检查。");
        Require(scan.Build == request.Build && scan.Reference == request.Reference && scan.Verdict is "depot" or "reviewed" or "package", "该目录尚未通过基底检查，请重新核对版本和差异。");
        Require(!linked || (scan.Verdict == "package" && scan.LinkableBytes > 0 && !scan.WithBackup),
            scan.LinkReason.Length > 0 ? scan.LinkReason : "请使用完整游戏目录，同盘 NTFS 才支持链接。");
        var reference = Ref(scan.Build);
        var proof = Proof(reference);
        Require(State.Bases.All(x => x.Build != scan.Build || !x.Healthy), "此版本已有可用基底，可以直接创建环境。");
        using var stage = new Stage(this);
        var files = Combine(stage.Path, "files");
        Directory.CreateDirectory(files);
        var trusted = scan.Verdict is "depot" or "package";
        var entries = scan.Verdict switch
        {
            "package" => Standalone.Read(scan.Directory, reference),
            "depot" => SteamDepot.Read(scan.Depot, proof!),
            _ => ReviewedFiles(scan.Directory, reference)
        };
        // Validate the original depot before excluding the DLL from materialization.
        entries.RemoveAll(e => CI.Equals(e.Rel, "steam_api64.dll"));
        var total = entries.Sum(x => x.Size);
        if (trusted)
            ReturnAssets();
        var pool = trusted && !linked ? ProtectedAssets() : [];
        Disk.Space(Root, entries.Where(e => !(linked || pool.ContainsKey(e.Size)) || !SharedAssets.Eligible(e.Rel, e.Size)).Sum(e => e.Size));
        long bytes = 0;
        var records = new List<FileRecord>();
        foreach (var entry in entries)
        {
            var rel = entry.Rel;
            var source = Source(scan.Directory, scan.WithBackup, rel);
            Require(File.Exists(source) && new FileInfo(source).Length == entry.Size, "缺少正确的原始文件：" + rel);
            var output = Disk.Child(files, rel);
            var record = linked && SharedAssets.Eligible(rel, entry.Size)
                ? ReferenceAsset(source, entry, work, bytes, total)
                : MaterializeAsset(source, output, entry, pool, work, bytes, total);
            var expected = reference.Files.FirstOrDefault(k => CI.Equals(k.Path, rel));
            Require(expected == null || expected.Sha256 == record.Sha256, "关键文件在检查后发生了变化：" + rel);
            records.Add(record);
            bytes += record.Bytes;
        }
        Require(reference.Files.All(x => records.Any(r => CI.Equals(r.Path, x.Path) && r.Sha256 == x.Sha256)), "基底缺少必要组件。");
        Disk.Write(Combine(stage.Path, "index.json"), records);
        work.Token.ThrowIfCancellationRequested();
        var id = NewId();
        var item = new ClientBase(id, scan.Version, scan.Build, scan.Reference, scan.Directory,
            scan.Verdict, Now(), bytes, records.Where(f => f.Shared).Sum(x => x.Bytes), records.Count, Linked: linked, SteamSource: scan.SteamSource || scan.Reference == "steam-win64");
        if (!linked) PoolImport(files, records);
        Directory.Move(stage.Path, Location("bases", id));
        if (linked) State.Schema = 3;
        State.Bases.Add(item);
        Commit("建立客户端基底", item.Version + " · " + item.Count + " 个文件");
        return item;
    }
    private static List<SteamDepot.Entry> ReviewedFiles(string dir, ClientReference reference)
    {
        // A reviewed key-only baseline is always a private copy. Never import
        // additional executable code from a directory by wildcard.
        var entries = new List<SteamDepot.Entry>();
        foreach (var key in reference.Files)
            entries.Add(new(key.Path, key.Bytes, ""));
        var data = Combine(dir, "rf4_x64_Data");
        Require(Directory.Exists(data), "客户端资源目录不完整。");
        foreach (var path in Disk.Files(data))
        {
            var rel = Disk.Rel(dir, path);
            if (entries.Exists(x => CI.Equals(rel, x.Rel)))
                continue;
            Require(!new[] { ".dll", ".exe", ".bat", ".cmd", ".ps1", ".com", ".scr" }.Contains(GetExtension(path), CI),
                "关键清单之外还有程序组件，需要完整 Steam 下载记录。");
            entries.Add(new(rel, new FileInfo(path).Length, ""));
        }
        return entries;
    }
    internal List<FileRecord> Index(string group, string id) =>
        Disk.Read<List<FileRecord>>(Combine(Location(group, id), "index.json"));
    public ClientBase Optimize(string id, Work work)
    {
        var item = State.Base(id);
        Require(!item.Linked, "原目录链接模式已按需复用。");
        Require(item.Proof is "depot" or "package" && item.Healthy, "此基底需要完整构建核验后才能优化。");
        ReturnAssets();
        var files = Index("bases", id);
        long size = files.Where(f => !f.Shared && SharedAssets.Eligible(f.Path, f.Bytes)).Sum(f => f.Bytes);
        long n = 0;
        for (int i = 0; i < files.Count; i++)
        {
            var f = files[i];
            if (f.Shared || !SharedAssets.Eligible(f.Path, f.Bytes))
                continue;
            var path = Disk.Child(BasePath(id), f.Path);
            Require(f.Sha256 == Disk.Transfer(path, null, f.Path, work, "检查可共享资源", n, size).Sha256, "基底文件变化，请完整检查。");
            if (SharedAssets.Protect(path))
                files[i] = f with
                {
                    Shared = true,
                    VerifiedWrite = File.GetLastWriteTimeUtc(path).Ticks
                };
            n += f.Bytes;
        }
        Disk.Write(Combine(Location("bases", id), "index.json"), files);
        PoolImport(BasePath(id), files);
        var updated = item with
        {
            SharedBytes = files.Where(f => f.Shared).Sum(f => f.Bytes)
        };
        State.Bases[State.Bases.IndexOf(item)] = updated;
        Commit("优化资源复用", updated.Version);
        return updated;
    }
    public ClientBase VerifyBase(string id, Work work)
    {
        var item = State.Base(id);
        var records = Index("bases", id);
        long n = 0;
        var stamps = new List<FileRecord>();
        var good = true;
        try
        {
            foreach (var file in records)
            {
                var src = ReadBaseFile(id, file);
                if (!File.Exists(src) || (file.Shared && !item.Linked && !SharedAssets.Protected(src)) ||
                    Disk.Transfer(src, null, file.Path, work, "重新校验基底", n, item.Bytes).Sha256 != file.Sha256)
                {
                    good = false;
                    break;
                }
                n += file.Bytes;
                stamps.Add(file with
                {
                    VerifiedWrite = File.GetLastWriteTimeUtc(src).Ticks
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch
        {
            State.Bases[State.Bases.IndexOf(item)] = item with
            {
                Healthy = false
            };
            Commit("基底检查未完成", item.Version, status: "error");
            throw;
        }
        var result = item with
        {
            Healthy = good && n == item.Bytes && records.Count == item.Count
        };
        if (result.Healthy)
            Disk.Write(Combine(Location("bases", id), "index.json"), stamps);
        State.Bases[State.Bases.IndexOf(item)] = result;
        Commit("校验客户端基底", result.Healthy ? "完整" : "文件已变更", status: result.Healthy ? "ok" : "error");
        return result;
    }
}
