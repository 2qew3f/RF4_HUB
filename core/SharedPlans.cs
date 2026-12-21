using System.Text.RegularExpressions;

namespace Rf4Hub;

internal static class SharedPlans
{
    internal static SharePlan Export(Setup s, bool includeSettings, Func<string, ClientBase> findBase,
        Func<string, Package> package)
    {
        var b = findBase(s.BaseId);
        var server = package(s.ServerId);
        var fw = s.HasClient ? package(s.FrameworkId) : null;
        var slots = s.Mods.Select(slot =>
        {
            var pkg = package(slot.PackageId);
            var m = pkg.Mod!;
            Dictionary<string, string>? settings = null;
            if (includeSettings && slot.Settings != null)
                settings = slot.Settings.Where(x => Regex.IsMatch(x.Value, @"^(true|false|[0-9]{1,4}([.][0-9]{1,3})?)$") &&
                    !Regex.IsMatch(x.Key, "token|password|key|pin|auth|account|secret|cookie", RegexOptions.IgnoreCase))
                    .ToDictionary();
            return new PlanMod(m.Id, m.Version, pkg.Digest, slot.Enabled, settings);
        }).ToList();
        return new(1, b.Version, b.Build, server.Version, server.Digest, fw?.Version ?? "", fw?.Digest ?? "",
            s.Region, s.Strict, slots, s.LogLevel, s.KeepPureServer, s.RegionExplicit);
    }

    internal static PlanCheck Resolve(SharePlan plan, IReadOnlyList<ClientBase> bases, IReadOnlyList<Package> packages)
    {
        var region = GameRegions.Normalize(plan.Region);
        Require(plan.Schema == 1 && plan.Mods is { Count: <= 200 } && region.Length > 0 && plan.ServerHash != null &&
            plan.FrameworkHash != null && plan.Framework != null && plan.LogLevel is "info" or "debug" or "warn" or "error",
            "请提供 RF4 Hub v1 方案。");
        List<string> missing = [];
        var b = bases.FirstOrDefault(x => x.Healthy && x.Version == plan.GameVersion && x.Build == plan.Build);
        if (b == null)
            missing.Add("游戏基底 " + plan.GameVersion + " · " + plan.Build);
        var srv = packages.FirstOrDefault(x => x.Kind is "server" or "enhanced" && x.Digest == plan.ServerHash && x.Version == plan.Server);
        if (srv == null)
            missing.Add("服务端 " + plan.Server);
        var fw = packages.FirstOrDefault(x => x.Kind == "framework" && x.Digest == plan.FrameworkHash && x.Version == plan.Framework);
        if (fw == null && (plan.FrameworkHash != "" || plan.Framework != ""))
            missing.Add("客户端框架 " + plan.Framework);
        var slots = new List<Slot>();
        foreach (var m in plan.Mods)
        {
            Require(m?.Id != null && m.Digest != null && m.Version != null, "方案中的 Mod 信息不全。");
            var pkg = packages.FirstOrDefault(x => x.Mod?.Id == m.Id && x.Digest == m.Digest && x.Version == m.Version);
            if (pkg == null)
                missing.Add(m.Id + " " + m.Version);
            else
                slots.Add(new(pkg.Id, m.Enabled, m.Settings));
        }
        var setup = new Setup(b?.Id ?? "", srv?.Id ?? "", fw?.Id ?? "", region, plan.LogLevel, slots,
            plan.Strict, plan.KeepPureServer, RegionExplicit: plan.RegionExplicit);
        return new(plan, setup, missing);
    }
}
