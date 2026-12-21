namespace Rf4Hub;

internal sealed class ModCompatibility(Func<Package, bool> supportsProviders, Func<Package, IReadOnlySet<string>> waterFeatures)
{
    private const string WaterApi = Vault.WaterApi;
    private static readonly string[] Server09 = ["map.primary@1", "placement.fish@1", "placement.item@1",
        "vehicle.seat@1", "water.habitat@1", "water.services@1"];

    internal static void CheckMod(ModInfo m, Setup s, string game, bool enhanced, List<string> blocks, List<string> notes)
    {
        if (!Vault.SupportedApi(m.ApiVersion))
            blocks.Add($"{m.Name} 需要 MOD 接口 {m.ApiVersion}。");
        if (m.GameVersion != "*" && m.GameVersion != game)
            blocks.Add(m.Name + " 的游戏版本不匹配。");
        if (m.NativePatch)
            blocks.Add(m.Name + " 要改写原始场景，需要独立补丁环境；当前不会写入共享资源。");
        if (m.Client && !s.HasClient)
            blocks.Add(m.Name + " 需要客户端 MOD 增强版。");
        if (m.Server && !enhanced)
            blocks.Add(m.Name + " 需要服务端 MOD 增强版。");
        if (m.Required && !s.HasClient)
            blocks.Add(m.Name + " 要求客户端参与协商。");
        if (m.Required && !s.Strict)
            notes.Add(m.Name + " 要求双端匹配，建议开启严格协商。");
        if (m.EntryFiles.Any(path => path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            notes.Add(m.Name + " 包含本地代码，请确认来源。");
    }

    internal void Check(IReadOnlyDictionary<string, ModInfo> selected, Package? framework, Package srv,
        List<string> blocks, List<string> notes)
    {
        CheckContracts(selected, framework, srv, blocks);
        if (framework?.Version == WaterApi && srv.ServerApi == WaterApi)
            ReviewWaterFeatures(selected.Values, framework, srv, notes);
        foreach (var mod in selected.Values)
            if (mod.ContentProvider is { } provider && selected.TryGetValue(provider, out var found) && !found.Client)
                blocks.Add(mod.Name + " 指定的前置缺少客户端部分：" + provider);
        if (framework != null && selected.Values.Any(m => m.ContentProvider != null || m.Capabilities.Contains("content.provider")) &&
            (framework.Id.StartsWith('@') ? framework.ClientFeatures?.Contains("content.provider@1") != true : !supportsProviders(framework)))
            blocks.Add("所选客户端缺少内容扩展接口。请先导入支持 contentProvider 的 MOD 增强版客户端，再选择该版本。");
        if (selected.Values.Select(x => x.WireHash).Where(x => x != null).Distinct().Count() > 1)
            blocks.Add("多个扩展声明了不同的全局配置资源。");
    }

    private static void CheckContracts(IReadOnlyDictionary<string, ModInfo> selected, Package? framework, Package srv,
        List<string> blocks)
    {
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var mod in selected.Values)
        {
            if (mod.ApiVersion == WaterApi)
            {
                if (mod.Client && framework?.Version != WaterApi)
                    blocks.Add($"需要 OFCM 0.9.0 客户端：{mod.Id}");
                if (mod.Server && srv.ServerApi != WaterApi)
                    blocks.Add($"需要 OFCM 0.9.0 服务端：{mod.Id}");
            }
            if (mod.Contract is not { } contract) continue;
            foreach (var feature in contract.Client)
                if (framework?.Version != WaterApi || !Vault.Client09.Contains(feature) ||
                    framework.ClientFeatures?.Contains(feature) != true)
                    blocks.Add($"客户端缺少运行能力：{mod.Id} / {feature}");
            foreach (var feature in contract.Server)
                if (srv.ServerApi != WaterApi || !Server09.Contains(feature))
                    blocks.Add($"服务端缺少运行能力：{mod.Id} / {feature}");
            if (contract.Bindings is not { } index) continue;
            foreach (var key in index.Claims.Keys)
                if (!owners.TryAdd(key, mod.Id))
                    blocks.Add($"内容标识冲突：{mod.Id} / {owners[key]} / {key}");
            foreach (var (provider, key) in index.Imports.Distinct())
                if (mod.Id == provider || !mod.Dependencies.Contains(provider) ||
                    !selected.TryGetValue(provider, out var source) || source.Contract?.Bindings?.Exports.Contains(key) != true)
                    blocks.Add($"缺少直接依赖或鱼种导出：{mod.Id} / {provider} / {key}");
        }
    }

    private void ReviewWaterFeatures(IEnumerable<ModInfo> mods, Package framework, Package server, List<string> notes)
    {
        IReadOnlySet<string>? available = null;
        foreach (var mod in mods)
        {
            if (mod.Contract?.Bindings?.WaterFeatures is not { Count: > 0 } wanted) continue;
            available ??= framework.Id.StartsWith('@') ? new HashSet<string>() : waterFeatures(framework);
            var missing = wanted.Except(available).Order(StringComparer.Ordinal).Select(key => key switch
            {
                "nativeShelf" => "原版货架",
                "boatstation" => "码头售票",
                _ => "站点传送"
            }).ToArray();
            if (missing.Length != 0)
                notes.Add($"{mod.Name} 使用{string.Join("、", missing)}，当前客户端未确认支持。请核对地图作者指定的 OFCM 版本。");
            if (!wanted.Contains("boatstation") && !wanted.Contains("nativeShelf")) continue;
            static string Revision(Package p) => p.Source.StartsWith("local+", StringComparison.Ordinal) ? p.Source[6..] : p.Source;
            var clientRevision = Revision(framework);
            if (!Vault.HashId(clientRevision) || clientRevision != Revision(server))
                notes.Add($"{mod.Name} 的商店需要配套服务端，无法确认双端来自同一 OFCM 版本。请核对两端的构建记录。");
        }
    }
}
