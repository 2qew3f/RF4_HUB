namespace Rf4Hub;

public record InstallStep(string Key, string Label, string Action, long Bytes = 0, string Source = "",
    Vault.ModAsset? Asset = null, BuildRevision? Revision = null);
public sealed partial class Vault
{
    // Temporary selection keys are valid only in the planner. The persisted
    // setup, including queued work, always references verified package ids.
    public const string ClientIntent = "@client";
    public const string ServerIntent = "@enhanced";
    public const string StockIntent = "@stock:";
    public const string ModIntent = "@mod:";
    public string OfflineClient => Combine(Root, "components", "client-" + GameVersion + "-" + OfcmVersion + ".zip");

    // Inspect only known local locations. Never load a DLL, extract a ZIP or
    // traverse arbitrary game folders during a preview.
    private IEnumerable<string> ClientCandidates(string? game)
    {
        yield return OfflineClient;
        yield return Combine(AppContext.BaseDirectory, "components", GetFileName(OfflineClient));
        foreach (var entry in State.Externals.Where(x => x.Check.Version == GameVersion))
            yield return entry.Check.Directory;
        foreach (var b in State.Bases.Where(x => x.Version == GameVersion && x.Healthy).OrderByDescending(x => x.Id == game))
            yield return b.Source;
    }
    private static bool MatchesClient(string path, bool selected, bool build)
    {
        var files = (build ? BootstrapFiles.Take(2) : BootstrapFiles).Concat(RuntimeFiles);
        if (Directory.Exists(path))
        {
            var root = selected ? Archives.FindRoot(path, "BepInEx/core") : path;
            foreach (var file in files)
            {
                var full = Combine(root, file);
                if (!File.Exists(full)) return false;
                Disk.NoLinks(full);
            }
            return build || ApiVersion(Combine(root, ApiAssembly)) == OfcmVersion;
        }
        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        if (zip.Entries.Count is 0 or > 12000) return false;
        var entries = zip.Entries.Where(e => e.Length > 0).ToDictionary(e => e.FullName.Replace('\\', '/'), CI);
        const string marker = "BepInEx/interop/UnityEngine.CoreModule.dll";
        var roots = entries.Keys.Where(x => x.EndsWith("/" + marker, StringComparison.OrdinalIgnoreCase))
            .Select(x => x[..^marker.Length]).Where(x => x.Count(c => c == '/') == 1);
        var prefix = entries.ContainsKey(marker) ? "" : roots.SingleOrDefault();
        if (prefix == null || !files.All(f => entries.ContainsKey(prefix + f))) return false;
        if (build) return true;
        var api = entries[prefix + ApiAssembly];
        if (api.Length > 4 << 20) return false;
        using var stream = api.Open();
        var bytes = new byte[api.Length];
        stream.ReadExactly(bytes);
        return ApiVersion(new MemoryStream(bytes, false)) == OfcmVersion;
    }
    private string ClientSource(string? selected, string? game = null, bool build = false)
    {
        bool manual = !string.IsNullOrWhiteSpace(selected);
        IEnumerable<string> candidates = manual ? [selected!] : (build ? State.Packages
            .Where(p => p.Kind == "framework" && p.GameVersion == GameVersion)
            .Select(p => PackagePath(p.Id)) : Enumerable.Empty<string>()).Concat(ClientCandidates(game));
        if (build && !manual)
        {
            var leaf = "interop-" + GameVersion;
            candidates = candidates.Concat([Combine(Root, "components", leaf), Combine(AppContext.BaseDirectory, "components", leaf)])
                .Concat(ClientCandidates(game).Where(Directory.Exists).Select(dir => Combine(dir, "BepInEx/interop")));
        }
        foreach (var path in candidates.Distinct(CI))
        {
            if (string.IsNullOrEmpty(path) || !IsPathFullyQualified(path) || path.StartsWith(@"\\") || !Path.Exists(path))
                continue;
            try
            {
                var local = Disk.Input(path);
                if (build && InteropOnly(local))
                {
                    OfcmInventory.CheckReferences(local, bare:true);
                    return local;
                }
                if (!manual && !MatchesClient(local, false, build)) continue;
                OfcmInventory.Preview(local,GameVersion,build);
                return local;
            }
            catch (Exception e) when (e is IOException or HubError or UnauthorizedAccessException or
                InvalidDataException or ArgumentException or InvalidOperationException or BadImageFormatException)
            {
                if (manual) throw e as HubError ?? new HubError("无法读取客户端运行库，请检查目录权限或 ZIP 是否完整。");
                // An obsolete optional pack must not mask the next valid source.
            }
        }
        return "";
    }
    internal Package? InstalledClient(string version) => State.Packages.Find(p =>
        p.Kind == "framework" && p.GameVersion == version && p.Version == OfcmVersion);

    // A stock tag can have several builds. Reuse only the pinned simulator + overlay pair.
    internal static bool PinnedBuild(Package p) =>
        p.Kind == "enhanced" && p.Version == EnhancedBuild && p.Source == FrameworkPin;
    internal Package? InstalledEnhanced(string version) =>
        State.Packages.Find(p => p.GameVersion == version && PinnedBuild(p));

    public bool HasLocalClient() => ClientSource(null, build:true).Length != 0;
    public Package PrepareClient(Work work) => ImportFramework(ClientSource(null), work);

    public static bool NeedsPreparation(Setup s) => s.ServerId.StartsWith('@') ||
        s.FrameworkId.StartsWith('@') || s.Mods.Any(m => m.PackageId.StartsWith('@'));

    public async Task<ChangeSet> PreviewInstall(Setup s, string? existing, string? source, Work work)
    {
        if (!NeedsPreparation(s))
            return Plan(s, existing);
        Require(s.Mods.Count <= 200 && s.Mods.Count(m => m.PackageId.StartsWith(ModIntent, StringComparison.Ordinal)) <= 24,
            "请分批添加社区 MOD，每次最多 24 个。");
        var version = State.Base(s.BaseId).Version;
        var virtuals = new Dictionary<string, Package>();
        var steps = new List<InstallStep>();
        var failures = new List<string>();
        Package Stub(string id, string kind, string label, string ver, long size, ModInfo? mod = null) =>
            new(id, kind, ver, label, "", size, "", version, mod);
        void Stock(string tag)
        {
            string id = StockIntent + tag;
            var ready = State.Packages.Find(p => p.Kind == "server" && p.Version == tag && p.GameVersion == version);
            var rel = State.Releases.Find(r => r.Tag == tag && r.GameVersion == version);
            Require(ready != null || rel != null, "缺少匹配的纯净版服务端，请刷新版本或导入完整包。");
            virtuals[id] = ready ?? Stub(id, "server", "纯净版", tag, 3 * rel!.Bytes);
            steps.Add(new(id, "服务端 · 纯净版 " + tag, ready == null ? "下载并校验" : "已就绪", ready == null ? rel!.Bytes : 0));
        }

        var wantsClient = s.FrameworkId == ClientIntent && s.ClientRevision != "";
        var wantsServer = s.ServerId == ServerIntent && s.ServerRevision != "";
        if ((wantsClient && s.ClientRevision == "latest" || wantsServer && s.ServerRevision == "latest") &&
            State.RevisionsChecked == null)
        {
            try { await Discover(work, first:true); }
            catch (Exception e) when (!work.Token.IsCancellationRequested && e is HttpRequestException or
                TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
            { /* Keep the built-in fallback available offline. */ }
        }
        BuildRevision Pick(string value, string? tag = null) => Revision(value == "latest" ? "" : value, tag);
        if (s.FrameworkId == ClientIntent)
        {
            Require(version == GameVersion, "当前版本缺少匹配的客户端增强组件。");
            var client = wantsClient ? Pick(s.ClientRevision) : null;
            var available = client == null ? InstalledClient(version) : Built("framework", client);
            var path = "";
            try { if (available == null) path=ClientSource(source,s.BaseId,wantsClient); }
            catch (HubError ex) { failures.Add(ex.Message); }
            if (InteropOnly(path))
            {
                var cached = File.Exists(CachedTool(BepRuntime)) && new FileInfo(CachedTool(BepRuntime)).Length == BepRuntime.Bytes;
                steps.Add(new("tool", BepRuntime.Name, cached ? "校验缓存" : "下载并校验", cached ? 0 : BepRuntime.Bytes));
            }
            virtuals[ClientIntent] = available ?? Stub(ClientIntent, "framework", "客户端 MOD 增强版", OfcmVersion, 128L << 20);
            steps.Add(new(ClientIntent, "客户端 · MOD 增强版 " + OfcmVersion,
                available != null ? "已就绪" : path.Length == 0 ? "缺少本地组件" :
                wantsClient ? "下载源码并构建" : "复用本地组件", 0, path, Revision:client));
            if (available == null && path.Length == 0 && failures.Count==0)
                failures.Add(string.IsNullOrWhiteSpace(source)
                    ? "客户端增强需要匹配的本机运行组件。可在这里指定已有增强客户端或离线包。"
                    : "所选客户端组件不完整或版本不匹配，请重新选择。");
        }
        if (s.ServerId.StartsWith(StockIntent, StringComparison.Ordinal))
            Stock(s.ServerId[StockIntent.Length..]);
        if (s.ServerId == ServerIntent)
        {
            var server = wantsServer ? Pick(s.ServerRevision, s.StockTag) : Fallback;
            Require(version == server.Game, "游戏版本与服务端增强不匹配。");
            var ready = Built("enhanced", server);
            if (ready == null)
            {
                Stock(server.Stock);
                foreach (var tool in new[] { GoTool, GitTool })
                {
                    if (tool == GitTool && SystemGit() != null)
                        continue;
                    var cached = File.Exists(CachedTool(tool)) && new FileInfo(CachedTool(tool)).Length == tool.Bytes;
                    steps.Add(new("tool", tool.Name, cached ? "校验缓存" : "下载构建工具", cached ? 0 : tool.Bytes));
                }
            }
            virtuals[ServerIntent] = ready ?? Stub(ServerIntent, "enhanced", "服务端 MOD 增强版", server.Stock, 130L << 20);
            steps.Add(new(ServerIntent, "服务端 · MOD 增强版 " + server.Stock, ready == null ? "下载源码并构建" : "已就绪", Revision:server));
        }
        foreach (var slot in s.Mods.Where(x => x.PackageId.StartsWith(ModIntent, StringComparison.Ordinal)))
        {
            var key = slot.PackageId;
            if (virtuals.ContainsKey(key))
                continue;
            var entry = Listed(key[ModIntent.Length..]);
            var ready = State.Packages.Find(p => p.Mod?.Id == entry.Id && p.Version == entry.Version);
            ModAsset? asset = null;
            if (ready == null)
            {
                try
                {
                    var offers = await FindModAssets(entry.Id, work);
                    if (offers.Count == 1)
                        asset = offers[0];
                    else
                        failures.Add(entry.Name + " 缺少唯一匹配的发布包，请从本地导入或取消选择。");
                }
                catch (Exception e) when ((e is HttpRequestException or TaskCanceledException) && !work.Token.IsCancellationRequested)
                {
                    failures.Add(entry.Name + " 发布信息暂不可用，请重试或导入本地包。");
                }
            }
            var bundled = asset?.BundledCommit != null;
            var mod = new ModInfo(entry.Id, entry.Name, entry.Version, entry.ApiVersion,
                bundled && entry.Id == "community.ofcm.skip-intro" ? GameVersion : "*",
                entry.Sides.Contains("client"), entry.Sides.Any(x => x.StartsWith("server", StringComparison.Ordinal)),
                false, [], [], [], [], null, false, true, new());
            virtuals[key] = ready ?? Stub(key, "mod", entry.Name, entry.Version, asset?.Bytes ?? 0, mod);
            steps.Add(new(key, entry.Name + " " + entry.Version, ready != null ? "已就绪" : asset == null ? "需指定包" : bundled ? "提取随附示例" : "下载并校验",
                bundled ? 0 : asset?.Bytes ?? 0, bundled ? "Hub 随附 · " + asset!.Tag : entry.Repo, asset));
        }
        if (steps.Any(x => x.Key == ClientIntent && x.Action == "下载源码并构建") &&
            SystemGit() == null && !steps.Any(x => x.Label == GitTool.Name))
            steps.Insert(0,new("tool", GitTool.Name, "下载构建工具", File.Exists(CachedTool(GitTool)) ? 0 : GitTool.Bytes));
        var plan = PlanCore(s, existing, virtuals);
        plan.Blocks.AddRange(failures);
        long staging = steps.Any(x => x.Key == ServerIntent && x.Action != "已就绪") ? BuildSpace : 0;
        if (steps.Any(x => x.Key == ClientIntent && x.Action == "下载源码并构建")) staging += 512L << 20;
        return plan with
        {
            Steps = steps,
            Temporary = plan.Temporary + staging + steps.Sum(x => x.Bytes) * 3
        };
    }


    public async Task<Setup> Provision(ChangeSet plan, string? existing, Work work)
    {
        Require(plan.Blocks.Count == 0, "请先解决预览中的问题。");
        Disk.Space(Root, plan.Temporary);
        var ids = new Dictionary<string, string>();
        var s = plan.Proposed;
        var version = State.Base(s.BaseId).Version;
        foreach (var step in plan.Steps ?? [])
        {
            work.Token.ThrowIfCancellationRequested();
            var key = step.Key;
            if (key == "tool")
                continue;
            work.Report("准备 " + step.Label);
            Package item;
            if (key == ClientIntent)
                item = step.Revision is {} client ? await BuildClient(client.Commit, step.Source, work) :
                    InstalledClient(version) ?? ImportFramework(step.Source, work);
            else if (key == ServerIntent)
            {
                var server = step.Revision ?? throw new HubError("请重新预览。");
                item = Built("enhanced", server) ?? await BuildEnhanced(ids[StockIntent + server.Stock], null, work, server);
            }
            else if (key.StartsWith(StockIntent, StringComparison.Ordinal))
            {
                var tag = key[StockIntent.Length..];
                item = State.Packages.Find(p => p.Kind == "server" && p.Version == tag && p.GameVersion == version) ?? await Download(tag, work);
            }
            else
            {
                var entry = Listed(key[ModIntent.Length..]);
                item = State.Packages.Find(p => p.Mod?.Id == entry.Id && p.Version == entry.Version)
                    ?? await AcquireMod(entry.Id, step.Asset ?? throw new HubError("请重新预览社区 MOD。"), work);
                Require(item.Mod is { } m && m.Client == entry.Sides.Contains("client") &&
                    m.Server == entry.Sides.Any(x => x.StartsWith("server", StringComparison.Ordinal)), "MOD 运行端与名录不符，请重新预览。");
            }
            ids.Add(key, item.Id);
        }
        string Resolve(string key) => ids.GetValueOrDefault(key, key);
        var result = s with
        {
            ClientRevision = plan.Steps?.FirstOrDefault(x=>x.Key==ClientIntent)?.Revision?.Commit ?? s.ClientRevision,
            ServerRevision = plan.Steps?.FirstOrDefault(x=>x.Key==ServerIntent)?.Revision?.Commit ?? s.ServerRevision,
            ServerId = Resolve(s.ServerId),
            FrameworkId = Resolve(s.FrameworkId),
            Mods = s.Mods.Select(m => m with { PackageId = Resolve(m.PackageId) }).ToList()
        };
        work.Token.ThrowIfCancellationRequested();
        CheckPlan(result, existing);
        return result;
    }
}
