namespace Rf4Hub;

// One planning call, with an optional overlay of preview packages. No library writes.
internal sealed class SetupPlanner(
    Func<string, ClientBase> findBase,
    Func<string, Package> installed,
    Func<string, Setup> worldSetup,
    Func<Package, ModInfo> readContract,
    Action<Setup> checkCompanions,
    ModCompatibility compatibility,
    IReadOnlyDictionary<string, Package>? proposed = null)
{
    internal Package Lookup(string id) => proposed?.GetValueOrDefault(id) ?? installed(id);

    internal ChangeSet CheckPlan(Setup s, string? existing)
    {
        var plan = Plan(s, existing);
        Require(plan.Blocks.Count == 0, string.Join(" ", plan.Blocks));
        return plan;
    }

    internal ChangeSet Plan(Setup s, string? existing = null)
    {
        List<string> client = [], server = [], notes = [], blocks = [];
        var b = findBase(s.BaseId);
        Require(s.Mods is { Count: <= 200 }, "方案内的 Mod 数量超过上限。");
        var srv = Lookup(s.ServerId);
        Require(srv.Kind is "server" or "enhanced", "请选择有效的服务端。");
        var enhanced = srv.Kind == "enhanced";
        var framework = s.HasClient ? Lookup(s.FrameworkId) : null;
        if (framework != null)
            Require(framework.Kind == "framework", "请选择有效的客户端框架。");
        if (!b.Healthy)
            blocks.Add("基底需要重新检查。");
        if (!GameRegions.IsSupported(s.Region) || s.LogLevel is not ("info" or "debug" or "warn" or "error"))
            blocks.Add("本地环境配置不受支持。");
        if (srv.GameVersion != b.Version || (framework != null && framework.GameVersion != b.Version))
            blocks.Add("所选组件支持的游戏版本不同。");
        if (s.KeepPureServer && enhanced)
            blocks.Add("已锁定纯净版服务端，请先解除锁定或创建副本。");
        if (s.Strict && (!enhanced || framework == null))
            blocks.Add("严格协商需要双端框架。");
        var before = string.IsNullOrEmpty(existing) ? null : worldSetup(existing);
        var switching = DescribeComponents(s, before, b, srv, framework, client, server, blocks);
        var selected = new Dictionary<string, ModInfo>(CI);
        var seen = new HashSet<string>(CI);
        var changedServer = before != null && before.ServerId != s.ServerId;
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
            if (m.Contract?.Bindings == null && !package.Id.StartsWith('@'))
                m = readContract(package);
            ModCompatibility.CheckMod(m, s, b.Version, enhanced, blocks, notes);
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
        try { checkCompanions(s with { Mods = s.Mods.Where(x => !x.PackageId.StartsWith('@')).ToList() }); }
        catch (HubError ex) { blocks.Add(ex.Message); }
        var order = LoadOrder(selected, blocks);
        compatibility.Check(selected, framework, srv, blocks, notes);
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
        return new(s, client, server, notes.Distinct().ToList(), blocks.Distinct().ToList(),
            additional, bytes, changedServer && before != null, LoadOrder: blocks.Count == 0 ? order : []);
    }

    private long DescribeComponents(Setup s, Setup? before, ClientBase b, Package srv, Package? framework,
        List<string> client, List<string> server, List<string> blocks)
    {
        var enhanced = srv.Kind == "enhanced";
        long switching = 0;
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
            if (before.ServerId != s.ServerId)
            {
                var old = Lookup(before.ServerId);
                // A compatible preview may supply the static files for a different compiled commit.
                // An existing world must keep its resource lineage when toggling the overlay.
                string ResourceVersion(Package p) => p.Pair?.ResourceTag ??
                    (p.Id == Vault.ServerIntent ? s.StockTag : null) ?? p.Version.Split('+')[0];
                if (ResourceVersion(old) != ResourceVersion(srv) ||
                    old.Host?.Resources is {} resources && srv.Host?.Resources is {} replacement && resources != replacement)
                    blocks.Add("跨服务端版本请创建副本，当前环境只能切换同版本的纯净版和 MOD 增强版。");
                switching += srv.Bytes;
                server.Add("切换至" + (enhanced ? " MOD 增强版 " : "纯净版 ") + srv.Version);
            }
        }
        if (before != null && before.LogLevel != s.LogLevel)
            server.Add("日志级别 → " + s.LogLevel);
        if (before != null && !CI.Equals(before.Region, s.Region))
        {
            client.Add("游戏地区 → " + s.Region);
            server.Add("服务器地区 → " + s.Region);
        }
        if (before != null && before.Strict != s.Strict)
            server.Add(s.Strict ? "启用严格协商" : "使用可选协商");
        return switching;
    }

    private static List<string> LoadOrder(IReadOnlyDictionary<string, ModInfo> selected, List<string> blocks)
    {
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
        return order;
    }

    internal static Setup ResolveInstalled(ChangeSet plan, IReadOnlyDictionary<string, string> ids)
    {
        var s = plan.Proposed;
        string Resolve(string key) => ids.GetValueOrDefault(key, key);
        return s with
        {
            ClientRevision = plan.Steps?.FirstOrDefault(x => x.Key == Vault.ClientIntent)?.Revision?.Commit ?? s.ClientRevision,
            ServerRevision = plan.Steps?.FirstOrDefault(x => x.Key == Vault.ServerIntent)?.Revision?.Commit ?? s.ServerRevision,
            ServerId = Resolve(s.ServerId),
            FrameworkId = Resolve(s.FrameworkId),
            Mods = s.Mods.Select(m => m with { PackageId = Resolve(m.PackageId) }).ToList()
        };
    }

    internal static ChangeSet WithInstallation(ChangeSet plan, List<InstallStep> steps, List<string> added)
    {
        long staging = steps.FirstOrDefault(x => x.Key == Vault.ServerIntent && x.PackageId == null) switch
        {
            null => 0,
            { BuildOnline:true } => Vault.BuildSpace,
            _ => 512L << 20
        };
        if (steps.Any(x => x.Key == Vault.ClientIntent && x.Action != "已就绪")) staging += 768L << 20;
        return plan with
        {
            Steps = steps,
            AddedDependencies = added,
            Temporary = plan.Temporary + staging + steps.Sum(x => x.Stock?.Bytes ?? x.Bytes) * 3
        };
    }
}
