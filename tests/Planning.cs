using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private static void CheckPlanner()
    {
        var game = new ClientBase("base", "game", "build", "", "", "", "", 100, 70, 1);
        var server = new Package("server", "server", "v1", "", "hash", 10, "", game.Version);
        var client = new Package("client", "framework", Vault.WaterApi, "", "", 20, "", game.Version);
        var core = new ModInfo("core", "Core", "1", Vault.OfcmVersion, "*", true, false, false,
            [], [], [], [], null, false, true, new());
        var water = core with
        {
            Id = "lake", Name = "Lake", Server = true, Dependencies = ["core"], LoadAfter = ["z"],
            ApiVersion = Vault.WaterApi,
            Contract = new(["map.primary@1"], ["water.habitat@1"], 1, 0, 0)
            {
                Bindings = new() { WaterFeatures = { "waterStopMarkers" } }
            }
        };
        Package ModPackage(ModInfo mod, long bytes) => new(mod.Id, "mod", "1", "", "", bytes, "", game.Version, mod);
        var packages = new[] { server, client, ModPackage(core, 3), ModPackage(core with { Id = "z" }, 4) }
            .ToDictionary(p => p.Id);
        var overlay = new Dictionary<string, Package>
        {
            [server.Id] = server with { Kind = "enhanced", ServerApi = Vault.WaterApi, Bytes = 15 },
            [client.Id] = client with { ClientFeatures = ["map.primary@1"] },
            ["@mod:lake"] = ModPackage(water, 5) with { Id = "@mod:lake" }
        };
        var before = new Setup(game.Id, server.Id, client.Id, "CN", "info", [new("core")]);
        var setup = before with { Mods = [new("@mod:lake"), new("z"), new("core")] };
        var companions = new List<string>();
        SetupPlanner Planner(IReadOnlyDictionary<string, Package>? proposed) => new(
            _ => game, id => packages[id], _ => before, p => p.Mod!,
            s => companions.AddRange(s.Mods.Select(m => m.PackageId)),
            new(_ => throw new InvalidOperationException("Unexpected provider probe"), _ => new HashSet<string>()),
            proposed);
        var planner = Planner(overlay);
        var fresh = planner.CheckPlan(setup, null);
        Expect(fresh.LoadOrder!.SequenceEqual(["core", "z", "lake"]) && companions.SequenceEqual(["z", "core"]) &&
            fresh.Additional == 82 && fresh.Temporary == 82 && !fresh.SaveRisk &&
            fresh.Notices.Any(n => n.Contains("站点传送")),
            "overlay wins, dependency and loadAfter precede map, shared bytes excluded, dual files counted twice");
        var edit = planner.CheckPlan(setup, "existing");
        Expect(edit.SaveRisk && edit.Additional == 14 && edit.Temporary == 17 &&
            edit.Server.SequenceEqual(["启用 · Lake 1"]), "edits stage retained mods but only charge additions");
        var blocked = planner.Plan(setup with { KeepPureServer = true, Mods = [new("@mod:lake")] });
        Expect(blocked.LoadOrder is [] && blocked.Blocks.SequenceEqual([
            "已锁定纯净版服务端，请先解除锁定或创建副本。", "Lake 依赖 core，请先导入并启用。"]),
            "blocked plans preserve reason order and withhold load order");
        packages["lake"] = ModPackage(water, 5);
        var installed = SetupPlanner.ResolveInstalled(fresh, new Dictionary<string, string> { ["@mod:lake"] = "lake" });
        var actual = Planner(null).Plan(installed);
        Expect(installed.Mods[0].PackageId == "lake" && fresh.Proposed.Mods[0].PackageId == "@mod:lake" &&
            actual.Blocks.Contains("客户端缺少运行能力：lake / map.primary@1") &&
            actual.Blocks.Contains("服务端缺少运行能力：lake / water.habitat@1"),
            "installed plans use real capabilities and leave the preview intact");

        var profile = SharedPlans.Export(before, false, _ => game, id => packages[id]);
        var other = SharedPlans.Resolve(profile, [game with { Id = "other-base" }],
            [server with { Id = "other-server" }, client with { Id = "other-client" },
             packages["core"] with { Id = "other-mod" }]);
        Expect(other.Missing.Count == 0 && other.Setup is
            { BaseId: "other-base", ServerId: "other-server", FrameworkId: "other-client", Mods: [{ PackageId: "other-mod" }] },
            "shared plans bind to destination ids without a vault");
        var russian = before with { Region = "RU", RegionExplicit = true };
        Expect(planner.CheckPlan(russian, null).Blocks.Count == 0, "planner accepts supported game regions");
        var russianPlan = SharedPlans.Export(russian, false, _ => game, id => packages[id]);
        var resolvedRussian = SharedPlans.Resolve(russianPlan, [game], [server, client, packages["core"]]);
        Expect(russianPlan is { Region: "RU", RegionExplicit: true } &&
            resolvedRussian.Setup is { Region: "RU", RegionExplicit: true },
            "shared plans preserve explicit game region");
        Fails(() => SharedPlans.Resolve(russianPlan with { Region = "XX" }, [game], [server, client, packages["core"]]),
            "shared plans reject unsupported game regions");
    }

    private void CheckPlanningBoundary()
    {
        using var v = new Vault(Combine(temp, "planning"));
        var basic = Prepare(v);
        var mod = Mod(v, "demo.plan");
        var draft = basic with
        {
            LogLevel = "debug", KeepPureServer = true,
            Mods = [new(mod.Id, false, new() { ["zoom"] = "1.25", ["password"] = "123", ["folder"] = "private" })]
        };
        var shared = v.ExportPlan(draft, true);
        Expect(v.ExportPlan(draft).Mods.Single().Settings == null &&
            shared.Mods.Single().Settings is { Count: 1 } settings && settings["zoom"] == "1.25",
            "settings are opt-in and exclude credentials and arbitrary text");
        var file = Combine(temp, "plan.json");
        Disk.Write(file, shared);
        var resolved = v.ResolvePlan(Disk.Read<SharePlan>(file));
        Expect(shared.Schema == 1 && resolved.Missing.Count == 0 &&
            resolved.Setup is { KeepPureServer: true, LogLevel: "debug", Mods: [{ Enabled: false } slot] } &&
            slot.PackageId == mod.Id && slot.Settings!["zoom"] == "1.25" &&
            resolved.Setup.ServerId == basic.ServerId && resolved.Setup.FrameworkId == basic.FrameworkId,
            "v1 JSON round trip restores local package ids, options and disabled slots");
        var missing = v.ResolvePlan(shared with
        {
            Build = "other", ServerHash = "changed", FrameworkHash = "changed",
            Mods = [shared.Mods.Single() with { Digest = "changed" }]
        });
        Expect(missing.Missing.SequenceEqual(["游戏基底 " + shared.GameVersion + " · other",
            "服务端 " + shared.Server, "客户端框架 " + shared.Framework, "demo.plan " + mod.Version]) &&
            missing.Setup is { BaseId: "", ServerId: "", FrameworkId: "", Mods.Count: 0 },
            "missing exact matches stay unresolved in profile order");
        Fails(() => v.ResolvePlan(shared with { Schema = 2 }), "reject unknown profile schema");
        Fails(() => v.ResolvePlan(shared with { Mods = [null!] }), "reject incomplete profile slot");

        var release = ServerFixture(Combine(v.Root, "components", "planning.zip"));
        v.State.Releases.Add(release);
        var intent = Vault.StockIntent + release.Tag;
        var request = basic with { ServerId = intent, FrameworkId = "" };
        var game = v.State.Base(basic.BaseId);
        var count = v.State.Packages.Count;
        var preview = v.PreviewInstall(request, null, null, new(internet: false)).GetAwaiter().GetResult();
        Expect(preview.Blocks.Count == 0 && !preview.RequiresNetwork && v.State.Packages.Count == count &&
            preview.Additional == game.Bytes - game.SharedBytes + 3 * release.Bytes &&
            preview.Temporary == preview.Additional + 3 * release.Bytes,
            "local ZIP preview uses virtual package and staging sizes without installing");
        Fails(() => v.Plan(request), "preview packages never leak into ordinary planning");
        var installed = v.Provision(preview, null, new(internet: false)).GetAwaiter().GetResult();
        var server = v.State.Package(installed.ServerId);
        Expect(server.Version == release.Tag && !Vault.NeedsPreparation(installed) &&
            v.CheckPlan(installed).Additional == game.Bytes - game.SharedBytes + server.Bytes,
            "provision resolves the intent and plans with actual installed bytes");

        var ready = v.PreviewInstall(request, null, null, new(internet: false)).GetAwaiter().GetResult();
        var previous = v.State;
        v.Commit();
        v.Reload();
        previous.Packages.Clear();
        v.State.Bases[0] = game with { Healthy = false, Build = "new" };
        Expect(v.Plan(installed).Blocks.SequenceEqual(["基底需要重新检查。"]) &&
            v.ExportPlan(draft).Build == "new" && v.ResolvePlan(shared).Missing.Count == 1,
            "plan, export and resolution use the replacement library after reload");
        try { v.Provision(ready, null, new(internet: false)).GetAwaiter().GetResult(); }
        catch (HubError error) when (error.Message == "基底需要重新检查。")
        {
            Expect(v.State.Worlds.Count == 0, "provision rechecks current base before any world change");
            return;
        }
        throw new InvalidOperationException("Provision accepted a stale preview");
    }
}
