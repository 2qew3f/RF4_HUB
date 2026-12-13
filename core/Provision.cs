namespace Rf4Hub;

public record InstallStep(string Key, string Label, string Action, long Bytes = 0, string Source = "",
    Vault.ModAsset? Asset = null);
public sealed partial class Vault
{
    // Temporary selection keys are valid only in the planner. The persisted
    // setup, including queued work, always references verified package ids.
    public const string ClientIntent = "@client";
    public const string ServerIntent = "@enhanced";
    public const string StockIntent = "@stock:";
    public const string ModIntent = "@mod:";
    public string OfflineClient => Combine(Root, "components", "client-" + GameVersion + "-" + OfcmVersion + ".zip");

    private string ClientSource(string? selected)
    {
        if (!string.IsNullOrWhiteSpace(selected))
            return Disk.Input(selected);
        Disk.NoLinks(OfflineClient);
        if (File.Exists(OfflineClient))
            return OfflineClient;
        foreach (var entry in State.Externals)
        {
            var path = entry.Check.Directory;
            if (entry.Check.Version == GameVersion && IsPathFullyQualified(path) && !path.StartsWith(@"\\") &&
                File.Exists(Combine(path, "BepInEx", "plugins", "OFCM", "Rf4.Ofcm.Api.dll")) &&
                File.Exists(Combine(path, "BepInEx", "interop", "UnityEngine.CoreModule.dll")))
                return Disk.Input(path);
        }
        return "";
    }
    public bool HasLocalClient()
    {
        try
        {
            return ClientSource(null).Length > 0;
        }
        catch (Exception e) when (e is IOException or HubError or UnauthorizedAccessException) { return false; }
    }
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

        if (s.FrameworkId == ClientIntent)
        {
            Require(version == GameVersion, "当前版本缺少匹配的客户端增强组件。");
            var available = State.Packages.Find(p => p.Kind == "framework" && p.GameVersion == version && p.Version == OfcmVersion);
            var path = "";
            if (available == null)
            {
                work.Token.ThrowIfCancellationRequested();
                try
                {
                    path = ClientSource(source);
                    if (path.Length == 0)
                        failures.Add("客户端增强需要匹配的本机运行组件。可在这里指定已有增强客户端或离线包。");
                    else
                        OfcmInventory.Preview(path, version);
                }
                catch (Exception e) when (e is HubError or IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    path = "";
                    failures.Add(e is HubError ? e.Message : "无法读取客户端运行库，请检查目录权限或 ZIP 是否完整。");
                }
            }
            virtuals[ClientIntent] = available ?? Stub(ClientIntent, "framework", "客户端 MOD 增强版", OfcmVersion, 128L << 20);
            steps.Add(new(ClientIntent, "客户端 · MOD 增强版 " + OfcmVersion,
                available != null ? "已就绪" : path.Length > 0 ? "复用本地组件" : "缺少本地组件", 0, path));
        }
        if (s.ServerId.StartsWith(StockIntent, StringComparison.Ordinal))
            Stock(s.ServerId[StockIntent.Length..]);
        if (s.ServerId == ServerIntent)
        {
            var ready = State.Packages.Find(p => p.Kind == "enhanced" && p.GameVersion == version &&
                p.Version.Split('+')[0] == EnhancedSourceVersion);
            if (ready == null)
            {
                Stock(EnhancedSourceVersion);
                foreach (var tool in new[] { GoTool, GitTool })
                {
                    if (tool == GitTool && SystemGit() != null)
                        continue;
                    var cached = File.Exists(CachedTool(tool)) && new FileInfo(CachedTool(tool)).Length == tool.Bytes;
                    steps.Add(new("tool", tool.Name, cached ? "校验缓存" : "下载构建工具", cached ? 0 : tool.Bytes));
                }
            }
            virtuals[ServerIntent] = ready ?? Stub(ServerIntent, "enhanced", "服务端 MOD 增强版", EnhancedSourceVersion, 130L << 20);
            steps.Add(new(ServerIntent, "服务端 · MOD 增强版 " + EnhancedSourceVersion, ready == null ? "下载源码并构建" : "已就绪"));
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
        var plan = PlanCore(s, existing, virtuals);
        plan.Blocks.AddRange(failures);
        long staging = steps.Any(x => x.Key == ServerIntent && x.Action != "已就绪") ? BuildSpace : 0;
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
                item = State.Packages.Find(p => p.Kind == "framework" && p.Version == OfcmVersion && p.GameVersion == version)
                    ?? ImportFramework(step.Source, work);
            else if (key == ServerIntent)
                item = State.Packages.Find(p => p.Kind == "enhanced" && p.GameVersion == version && p.Version.Split('+')[0] == EnhancedSourceVersion)
                    ?? await BuildEnhanced(ids[StockIntent + EnhancedSourceVersion], null, work);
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
            ServerId = Resolve(s.ServerId),
            FrameworkId = Resolve(s.FrameworkId),
            Mods = s.Mods.Select(m => m with { PackageId = Resolve(m.PackageId) }).ToList()
        };
        work.Token.ThrowIfCancellationRequested();
        CheckPlan(result, existing);
        return result;
    }
}
