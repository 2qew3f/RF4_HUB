using System.Text.RegularExpressions;
namespace Rf4Hub;

public sealed partial class Vault
{
    private static readonly string[] LoaderTraces = ["BepInEx","doorstop_config.ini","winhttp.dll","Mods/OFCM",
        "rf4_ext.dll","version.dll","rf4_x64_Data/il2cpp_data/Metadata/global-metadata.dat"];
    // Only these user-installed components are moved by the explicit backup action.
    private static readonly string[] MovableExtras = ["BepInEx", "doorstop_config.ini", "winhttp.dll", "Mods/OFCM",
        "rf4_x64_Data/il2cpp_data/Metadata/global-metadata.dat"];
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
        var extras = LoaderTraces.Where(f => Path.Exists(Disk.Child(root, f))).ToList();
        if (backup)
        {
            Require(Directory.Exists(Combine(root, "_official_backup")), "未找到替换前的备份目录。");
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
            return new(root, "", build, "", version, "unknown", checks, extras, "", backup, 0, 0, server, service);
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
            var status = checks.Exists(c => c.State == "unreadable") ? "incomplete" :
                checks.Exists(c => c.State != "match") ? "different" : extras.Count > 0 ? "extra" : "package";
            var entries = status == "package" ? Standalone.Read(root, reference) : [];
            var (linkable, reason) = LinkOffer(root, entries);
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
        var verdict = checks.Exists(c => c.State == "unreadable") ? "incomplete" :
            checks.Exists(c => c.State != "match") ? "different" : extras.Count > 0 ? "extra" :
            depot.Length > 0 ? "depot" : reference.Review == "reviewed" ? "reviewed" : "candidate";
        return new(root, reference.Platform, reference.BuildId, reference.Review, version, verdict, checks, extras, depot, backup,
            depot == "" ? 0 : proof!.Bytes, depot == "" ? 0 : proof!.FileCount, server, service);
    }
    public ScanResult MoveExtras(ScanResult scan, Work work)
    {
        Require(!scan.WithBackup, "请先关闭“使用备份目录”，再移动当前目录中的附加项。");
        var root = Disk.Canonical(scan.Directory);
        Require(Directory.Exists(root) && !Disk.Inside(Root, root) && !Disk.Inside(root, Root) && !CI.Equals(root, Root),
            "请选择资料库外的游戏根目录。");
        Disk.NoLinks(root);

        var entries = MovableExtras
            .Select(rel => (Rel: rel, Source: Disk.Child(root, rel)))
            .Where(x => Path.Exists(x.Source))
            .ToArray();
        Require(entries.Length > 0, "未找到可移动的附加项，请重新检查目录。");
        Require(entries.All(x => scan.Extras.Contains(x.Rel, CI)), "目录内容已变化，请重新检查后再试。");

        var backup = Disk.Child(root, "_official_backup");
        Disk.NoLinks(backup);
        var moves = entries.Select(x => (x.Rel, x.Source, Target: Disk.Child(backup, x.Rel))).ToArray();
        foreach (var move in moves)
        {
            Disk.NoLinks(move.Source);
            Require(!Path.Exists(move.Target), "备份目录中已有同名附加项，请先处理后再试：" + move.Rel);
            Disk.NoLinks(move.Target);
        }

        Directory.CreateDirectory(backup);
        var completed = new List<(string Source, string Target)>();
        try
        {
            foreach (var move in moves)
            {
                MoveItem(move.Source, move.Target);
                completed.Add((move.Source, move.Target));
                work.Report("移动客户端附加项", completed.Count, moves.Length, move.Rel);
            }
        }
        catch
        {
            foreach (var move in completed.AsEnumerable().Reverse())
            {
                if (!Path.Exists(move.Target))
                    continue;
                MoveItem(move.Target, move.Source);
            }
            throw;
        }
        Commit("移动客户端附加项到备份", string.Join("、", moves.Select(x => x.Rel)));
        return Scan(root, false, scan.Depot, work, scan.RootServer);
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
