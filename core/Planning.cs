namespace Rf4Hub;

public sealed partial class Vault
{
    public ChangeSet Plan(Setup s, string? existing = null) => PlanCore(s, existing, null);

    private ChangeSet PlanCore(Setup s, string? existing, Dictionary<string,Package>? proposed)
    {
        Package Lookup(string id) => proposed?.GetValueOrDefault(id) ?? State.Package(id);
        List<string> client = [], server = [], notes = [], blocks = [];
        var b = State.Base(s.BaseId);
        Require(s.Mods is { Count: <= 200 }, "方案内的 Mod 数量超过上限。");
        var srv = Lookup(s.ServerId);
        Require(srv.Kind is "server" or "enhanced", "请选择有效的服务端。");
        var enhanced = srv.Kind == "enhanced";
        var framework = s.HasClient ? Lookup(s.FrameworkId) : null;
        if (framework != null)
            Require(framework.Kind == "framework", "请选择有效的客户端框架。");
        if (!b.Healthy)
            blocks.Add("基底需要重新检查。");
        if (s.Region != "CN" || s.LogLevel is not ("info" or "debug" or "warn" or "error"))
            blocks.Add("本地环境配置不受支持。");
        if (srv.GameVersion != b.Version || (framework != null && framework.GameVersion != b.Version))
            blocks.Add("所选组件支持的游戏版本不同。");
        if (s.KeepPureServer && enhanced)
            blocks.Add("已锁定纯净版服务端，请先解除锁定或创建副本。");
        if (s.Strict && (!enhanced || framework == null))
            blocks.Add("严格协商需要双端框架。");
        var before = string.IsNullOrEmpty(existing) ? null : State.World(existing).Setup;
        long switching = 0;
        bool changeService = before != null && before.ServerId != s.ServerId;
        if (before == null)
        {
            client.Add((b.Channel == Standalone.Channel ? "本地游戏 " : "Steam · 仅保留 ") + b.Version + (s.HasClient ? " · MOD 增强版 " + framework!.Version : " · 纯净版"));
            server.Add((enhanced ? "MOD 增强版 " : "纯净版 ") + srv.Version);
        }
        else
        {
            if (before.BaseId != s.BaseId) blocks.Add("切换游戏文件请创建独立副本。");
            if (before.KeepPureServer != s.KeepPureServer)
                server.Add(s.KeepPureServer ? "锁定纯净版服务端" : "解除纯净版锁定");
            if (before.FrameworkId != s.FrameworkId)
            {
                switching += framework?.Bytes ?? 0;
                client.Add(framework == null ? "切换至纯净版" : "切换至 MOD 增强版 " + framework.Version);
            }
            if (changeService)
            {
                var old = Lookup(before.ServerId);
                // A compatible preview may supply the static files for a different compiled commit.
                // An existing world must keep its resource lineage when toggling the overlay.
                string ResourceVersion(Package p) => p.Pair?.ResourceTag ??
                    (p.Id == ServerIntent ? s.StockTag : null) ?? p.Version.Split('+')[0];
                if (ResourceVersion(old) != ResourceVersion(srv) ||
                    old.Host?.Resources is {} resources && srv.Host?.Resources is {} replacement && resources != replacement)
                    blocks.Add("跨服务端版本请创建副本，当前环境只能切换同版本的纯净版和 MOD 增强版。");
                switching += srv.Bytes;
                server.Add("切换至" + (enhanced ? " MOD 增强版 " : "纯净版 ") + srv.Version);
            }
        }
        if (before != null && before.LogLevel != s.LogLevel)
            server.Add("日志级别 → " + s.LogLevel);
        if (before != null && before.Strict != s.Strict)
            server.Add(s.Strict ? "启用严格协商" : "使用可选协商");
        var selected = new Dictionary<string, ModInfo>(CI);
        var seen = new HashSet<string>(CI);
        var changedServer = changeService;
        var bytes = switching;
        long additional = switching;
        void Describe(ModInfo mod, string action)
        {
            var line = action + " · " + mod.Name + " " + mod.Version;
            if (mod.Client)
                client.Add(line);
            if (mod.Server)
            {
                server.Add(line);
                changedServer = true;
            }
        }
        foreach (var slot in s.Mods)
        {
            var package = Lookup(slot.PackageId);
            var m = package.Mod ?? throw new HubError("选中的组件不是 Mod。");
            if (!seen.Add(m.Id))
                blocks.Add("同一 Mod 只能保留一个版本：" + m.Id);
            var old = before?.Mods.Find(x => x.PackageId == slot.PackageId);
            if (old == null || old.Enabled != slot.Enabled)
                Describe(m, slot.Enabled ? "启用" : "停用");
            else if (JsonSerializer.Serialize(old.Settings) != JsonSerializer.Serialize(slot.Settings))
                Describe(m, "调整设置");
            if (slot.Settings != null)
            {
                foreach (var (key, val) in slot.Settings)
                    if (!m.Settings.ContainsKey(key) || val == null || val.Length > 512 || val.Any(char.IsControl))
                        blocks.Add("设置项无效：" + m.Id);
            }
            if (!slot.Enabled)
                continue;
            m = ReadContract(package);
            if (!SupportedApi(m.ApiVersion))
                blocks.Add($"{m.Name} 需要 MOD 接口 {m.ApiVersion}。");
            if (m.GameVersion != "*" && m.GameVersion != b.Version)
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
            selected[m.Id] = m;
            long amount = package.Bytes * (m.Client && m.Server ? 2 : 1);
            bytes += amount;
            if (old?.Enabled != true)
                additional += amount;
        }
        if (before != null)
        {
            foreach (var old in before.Mods.Where(x => s.Mods.All(slot => slot.PackageId != x.PackageId)))
                Describe(Lookup(old.PackageId).Mod!, "移除");
        }
        try { Companions(s with { Mods=s.Mods.Where(x=>!x.PackageId.StartsWith('@')).ToList() }); }
        catch (HubError ex) { blocks.Add(ex.Message); }
        List<string> order = [];
        var visit = new Dictionary<string, int>(CI);
        void Visit(string id)
        {
            if (visit.TryGetValue(id, out var phase))
            {
                if (phase == 1)
                    blocks.Add("发现循环依赖或加载顺序冲突：" + id);
                return;
            }
            visit[id] = 1;
            var m = selected[id];
            foreach (string dep in m.Dependencies)
                if (!selected.ContainsKey(dep))
                    blocks.Add($"{m.Name} 依赖 {dep}，请先导入并启用。");
                else
                    Visit(dep);
            foreach (string after in m.LoadAfter.Where(selected.ContainsKey))
                Visit(after);
            order.Add(id);
            visit[id] = 2;
        }
        foreach (var id in selected.Keys.Order(StringComparer.Ordinal))
            Visit(id);
        CheckContracts(selected, framework, srv, blocks);
        if (framework?.Version == WaterApi && srv.ServerApi == WaterApi)
            ReviewWaterFeatures(selected.Values, framework, srv, notes);
        foreach (var mod in selected.Values)
            if (mod.ContentProvider is { } provider && selected.TryGetValue(provider, out var found) && !found.Client)
                blocks.Add(mod.Name + " 指定的前置缺少客户端部分：" + provider);
        if (framework != null && selected.Values.Any(m => m.ContentProvider != null || m.Capabilities.Contains("content.provider")) &&
            (framework.Id.StartsWith('@') ? framework.ClientFeatures?.Contains("content.provider@1") != true : !SupportsContentProviders(framework)))
            blocks.Add("所选客户端缺少内容扩展接口。请先导入支持 contentProvider 的 MOD 增强版客户端，再选择该版本。");
        if (selected.Values.Select(x => x.WireHash).Where(x => x != null).Distinct().Count() > 1)
            blocks.Add("多个扩展声明了不同的全局配置资源。");
        if (before == null)
        {
            long fixedBytes = b.Bytes - b.SharedBytes + srv.Bytes + (framework?.Bytes ?? 0);
            additional += fixedBytes;
            bytes += fixedBytes;
            notes.Add("配置与存档独立保存，写保护不可用时将改为复制。");
        }
        if (changedServer && before != null)
            notes.Add("服务端内容有变化。已有存档将在应用前另行备份。");
        if (s.HasClient && enhanced)
            notes.Add("文件检查完成后，实际协商结果以本地登录为准。");
        return new(s, client, server, notes.Distinct().ToList(), blocks.Distinct().ToList(), additional, bytes, changedServer && before != null, LoadOrder: blocks.Count == 0 ? order : []);
    }

    public SharePlan ExportPlan(Setup s, bool includeSettings = false)
    {
        var b = State.Base(s.BaseId);
        var server = State.Package(s.ServerId);
        var fw = s.HasClient ? State.Package(s.FrameworkId) : null;
        var slots = s.Mods.Select(slot =>
        {
            var pkg = State.Package(slot.PackageId);
            var m = pkg.Mod!;
            Dictionary<string, string>? settings = null;
            if (includeSettings && slot.Settings != null)
                settings = slot.Settings.Where(x => System.Text.RegularExpressions.Regex.IsMatch(x.Value,
                    @"^(true|false|[0-9]{1,4}([.][0-9]{1,3})?)$") &&
                    !System.Text.RegularExpressions.Regex.IsMatch(x.Key, "token|password|key|pin|auth|account|secret|cookie",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToDictionary();
            return new PlanMod(m.Id, m.Version, pkg.Digest, slot.Enabled, settings);
        }).ToList();
        return new(1, b.Version, b.Build, server.Version, server.Digest, fw?.Version ?? "", fw?.Digest ?? "", s.Region, s.Strict, slots, s.LogLevel, s.KeepPureServer);
    }
    public PlanCheck ResolvePlan(SharePlan plan)
    {
        Require(plan.Schema == 1 && plan.Mods is { Count: <= 200 } && plan.Region == "CN" && plan.ServerHash != null &&
            plan.FrameworkHash != null && plan.Framework != null && plan.LogLevel is "info" or "debug" or "warn" or "error", "请提供 RF4 Hub v1 方案。");
        List<string> missing = [];
        var b = State.Bases.Find(x => x.Healthy && x.Version == plan.GameVersion && x.Build == plan.Build);
        if (b == null)
            missing.Add("游戏基底 " + plan.GameVersion + " · " + plan.Build);
        var srv = State.Packages.Find(x => x.Kind is "server" or "enhanced" && x.Digest == plan.ServerHash && x.Version == plan.Server);
        if (srv == null)
            missing.Add("服务端 " + plan.Server);
        var fw = State.Packages.Find(x => x.Kind == "framework" && x.Digest == plan.FrameworkHash && x.Version == plan.Framework);
        if (fw == null && (plan.FrameworkHash != "" || plan.Framework != ""))
            missing.Add("客户端框架 " + plan.Framework);
        var slots = new List<Slot>();
        foreach (var m in plan.Mods)
        {
            Require(m?.Id != null && m.Digest != null && m.Version != null, "方案中的 Mod 信息不全。");
            var pkg = State.Packages.Find(x => x.Mod?.Id == m.Id && x.Digest == m.Digest && x.Version == m.Version);
            if (pkg == null)
                missing.Add(m.Id + " " + m.Version);
            else
                slots.Add(new(pkg.Id, m.Enabled, m.Settings));
        }
        return new(plan, new(b?.Id ?? "", srv?.Id ?? "", fw?.Id ?? "", plan.Region, plan.LogLevel, slots, plan.Strict, plan.KeepPureServer), missing);
    }
    public ChangeSet CheckPlan(Setup s, string? id = null)
    {
        var plan = Plan(s, id);
        Require(plan.Blocks.Count == 0, string.Join(" ", plan.Blocks));
        return plan;
    }
}
