using static Rf4Hub.BuildTools;
using static Rf4Hub.ClientRuntimeSources;
using static Rf4Hub.Vault;

namespace Rf4Hub;

// Only the reviewed steps survive this local-only preview. Never publish virtual packages.
internal sealed class InstallPreview(string version, BuildCatalog catalog, ClientRuntimeSources runtimes,
    ServerSources servers, BuildTools tools, ReleaseAssets assets, Work work)
{
    internal Dictionary<string, Package> Packages { get; } = [];
    internal List<InstallStep> Steps { get; } = [];
    internal List<string> Failures { get; } = [];

    internal sealed class MissingManifest(string id) : Exception
    {
        public string Id { get; } = id;
    }

    // A catalog row cannot describe transitive requirements. Inspect the checksum-verified
    // ZIP in staging first, without registering it or changing any environment.
    internal async Task<ModInfo> Mod(string key, Func<string, CommunityMod> listed,
        Func<CommunityMod, Work, ModAsset?> cached, Func<CommunityMod, ModAsset, string, Work, Task<Package>> inspect)
    {
        if (Packages.TryGetValue(key, out var prior)) return prior.Mod!;
        Require(Packages.Count < 24, "请分批添加社区 MOD，每次最多 24 个。");
        var entry = listed(key[ModIntent.Length..]);
        if (catalog.InstalledMod(entry) is {} local)
        {
            Packages.Add(key, local);
            Steps.Add(new(key, entry.Name + " " + entry.Version, "已就绪", PackageId:local.Id, Digest:local.Digest));
            return local.Mod!;
        }
        var asset = Sample(entry) ?? cached(entry, work) ?? throw new MissingManifest(entry.Id);
        var preview = await inspect(entry, asset, key, work);
        Packages.Add(key, preview);
        var bundled = asset.BundledCommit != null;
        Steps.Add(new(key, entry.Name + " " + entry.Version, bundled ? "提取随附示例" : "从缓存安装",
            0, bundled ? "Hub 随附 · " + asset.Tag : entry.Repo, asset, Digest:preview.Digest));
        return preview.Mod!;
    }

    internal Setup Select(Setup s, string? source, bool needsWater)
    {
        var paired = s.FrameworkId == ClientIntent && s.ServerId == ServerIntent &&
            s.ClientRevision == "latest" && s.ServerRevision == "latest";
        BuildRevision Pick(string value, string kind, string? tag) =>
            catalog.Pick(value, kind, tag, paired, needsWater, !string.IsNullOrWhiteSpace(source));
        if (s.FrameworkId == ClientIntent)
        {
            Require(version == GameVersion, "当前版本缺少匹配的客户端增强组件。");
            var client = s.ClientRevision == "" ? null : Pick(s.ClientRevision, "framework", paired ? s.StockTag : null);
            Client(client, source, s.BaseId);
        }
        if (s.ServerId.StartsWith(StockIntent, StringComparison.Ordinal))
            Stock(s.ServerId[StockIntent.Length..]);
        if (s.ServerId == ServerIntent)
        {
            var server = s.ServerRevision == "" ? Fallback : Pick(s.ServerRevision, "enhanced", s.StockTag);
            s = s with { StockTag = Enhanced(server, s.StockTag) };
        }
        if (Steps.Any(x => x.Key == ClientIntent && x.BuildOnline && x.Source.Length != 0) &&
            SystemGit() == null && !Steps.Any(x => x.Label == GitTool.Name))
            Steps.Insert(0, new("tool", GitTool.Name, "下载构建工具", tools.VerifiedTool(GitTool, work) ? 0 : GitTool.Bytes));
        return s;
    }

    private Package Stub(string id, string kind, string label, string ver, long size) =>
        new(id, kind, ver, label, "", size, "", version);

    private void Stock(string tag, BuildRevision? revision = null)
    {
        string id = StockIntent + tag;
        var ready = revision == null ? catalog.Stock(tag, version) : catalog.FindStock(revision, tag);
        var rel = catalog.Release(tag, version);
        Require(ready != null || rel != null, "缺少匹配的纯净版服务端，请刷新版本或导入完整包。");
        Packages[id] = ready ?? Stub(id, "server", "纯净版", tag, 3 * rel!.Bytes);
        string label = "服务端 · 纯净版 " + tag;
        if (ready != null)
        {
            Steps.Add(new(id, label, "已就绪", PackageId:ready.Id, Digest:ready.Digest));
            return;
        }
        Require(revision == null || BuildCatalog.ResourcesMatch(revision, tag, version, rel!.Host), Contracts.Error);
        var stock = servers.Check(rel!, work);
        var action = stock.Kind switch
        {
            "offline" or "library" or "bundled" => "使用本地服务包",
            "cache" or "complete" => "从缓存安装",
            "invalid" => "本地服务包校验失败。请选择匹配的原始 ZIP 或明确选择重新下载。",
            "partial" => "尝试续传",
            _ => "下载并校验"
        };
        if (stock.Kind == "invalid") Failures.Add(action);
        Steps.Add(new(id, label, action, stock.Kind is "partial" or "missing" ? stock.Bytes : 0,
            stock.Local ? stock.ResourceName ?? rel!.Name : "GitHub · OpenFisherCommunity", Stock:stock));
    }

    private void Client(BuildRevision? client, string? source, string game)
    {
        var available = client == null ? catalog.InstalledClient(version) : catalog.Built("framework", client);
        var path = "";
        OfcmInventory? inventory = null;
        try
        {
            if (available == null && client?.Release == null)
                path = runtimes.Select(source, game, build: client != null,
                    inspect: manifest => inventory = manifest, water: client?.Api == WaterApi);
        }
        catch (HubError ex) { Failures.Add(ex.Message); }
        if (client?.Release == null && InteropOnly(path))
        {
            var cached = tools.VerifiedTool(BepRuntime, work);
            Steps.Add(new("tool", BepRuntime.Name, cached ? "校验缓存" : "下载并校验", cached ? 0 : BepRuntime.Bytes));
        }
        var api = available?.Version ?? client?.Api ?? inventory?.Api ?? OfcmVersion;
        if (client is { Api: WaterApi, Release: null } && available == null && path.Length == 0 && Failures.Count == 0)
            Failures.Add(NeedScene);
        Packages[ClientIntent] = available ?? Stub(ClientIntent, "framework", "客户端 MOD 增强版", api, 192L << 20)
            with { ClientFeatures = api == WaterApi ? client?.Release != null ? Client09 : inventory?.Features : null };
        var label = "客户端 · MOD 增强版 " + api;
        if (client?.Release != null)
        {
            try { Steps.Add(runtimes.Review(catalog, client, source, work, assets, game)); }
            catch (HubError ex)
            {
                Failures.Add(ex.Message);
                Steps.Add(new(ClientIntent, label, "缺少本地组件", Revision:client));
            }
        }
        else
        {
            Steps.Add(new(ClientIntent, label, available != null ? "已就绪" : path.Length == 0 ? "缺少本地组件" :
                client != null ? "下载源码并构建" : "复用本地组件", Source:path, Revision:client,
                BuildOnline:available == null && client != null));
            if (available == null && path.Length == 0 && Failures.Count == 0)
                Failures.Add(MissingClient(source));
        }
    }

    private string Enhanced(BuildRevision server, string? tag)
    {
        Require(version == server.Game, "游戏版本与服务端增强不匹配。");
        var ready = catalog.Built("enhanced", server, tag);
        var resource = ready?.Pair?.ResourceTag ?? catalog.ResourceTag(server, tag);
        if (ready == null)
        {
            Stock(resource, server);
            // A published server archive already contains the four verified
            // processes. Do not ask players to install a compiler or Git.
            if (server.Release?.Server == null)
            {
                foreach (var tool in new[] { GoTool, GitTool })
                {
                    if (tool == GitTool && SystemGit() != null)
                        continue;
                    var cached = tools.VerifiedTool(tool, work);
                    Steps.Add(new("tool", tool.Name, cached ? "校验缓存" : "下载构建工具", cached ? 0 : tool.Bytes));
                }
            }
        }
        Packages[ServerIntent] = ready ?? Stub(ServerIntent, "enhanced", "服务端 MOD 增强版", server.ServerVersion, 130L << 20)
            with { ServerApi = server.Api, Host = server.Host };
        if (!assets.CanPrepare(catalog, runtimes, server, false)) Failures.Add("此预览版已下架，请选择可用版本。");
        var action = ready != null ? "已就绪" : server.Release switch
        {
            { Server: not null } => "安装预编译服务端",
            not null => "应用补丁并构建",
            null => "下载源码并构建"
        };
        var asset = server.Release?.Server ?? server.Release?.Overlay;
        var bytes = ready == null && asset != null && !assets.Verified(asset, work) ? asset.Bytes : 0;
        Steps.Add(new(ServerIntent, "服务端 · MOD 增强版 " + server.ServerVersion, action, bytes,
            Revision: server, PackageId: ready?.Id, Digest: ready?.Digest,
            BuildOnline: ready == null && server.Release?.Server == null, ResourceTag: resource));
        return resource;
    }
}
