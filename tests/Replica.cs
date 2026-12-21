using Rf4Hub;
using static System.IO.Path;
using static Scenarios;
using static Rf4Hub.Guard;

internal static class Replica
{
    // Use only disposable worlds. The source provides immutable, hash-checked
    // package contents; it never provides saved games, local paths or login data.
    internal static void Run(string source, string? benchmark = null, string? ui = null)
    {
        var scratch = Combine(GetDirectoryName(source)!, "hub-check-" + NewId());
        try
        {
            using var v = new Vault(scratch);
            using (var original = new Vault(source))
            {
                var b = original.State.Bases.Single(x => x.Healthy && x.Channel == Standalone.Channel);
                foreach (var pkg in original.State.Packages)
                {
                    Disk.CopyTree(original.Location("packages", pkg.Id), v.Location("packages", pkg.Id), new(), "QA");
                    v.State.Packages.Add(pkg);
                }
                var files = original.Index("bases", b.Id);
                foreach (var f in files)
                {
                    string input = original.ReadBaseFile(b.Id, f);
                    string target = Disk.Child(v.BasePath(b.Id), f.Path);
                    if (f.Shared)
                        Require(SharedAssets.Link(input, target), "隔离验证需要受保护的同卷资料库。");
                    else
                        Require(Disk.Transfer(input, target, f.Path, new()).Sha256 == f.Sha256, "源文件不匹配。");
                }
                Disk.Write(Combine(v.Location("bases", b.Id), "index.json"), files);
                v.PoolImport(v.BasePath(b.Id), files);
                v.State.Bases.Add(b);
                foreach (var world in original.State.Worlds.Where(w => !w.Archived))
                    v.Create(world.Name, world.Cover, world.Setup with
                    {
                        BaseId = b.Id
                    }, new());
            }
            if (ui != null)
            {
                v.Dispose();
                var start = new System.Diagnostics.ProcessStartInfo(ui) { UseShellExecute = false, WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden };
                start.ArgumentList.Add("--workspace");
                start.ArgumentList.Add(scratch);
                start.Environment["RF4HUB_UI_CHECK"] = "1";
                start.Environment["RF4HUB_CHECK_COMMIT"] = "1";
                using var proc = System.Diagnostics.Process.Start(start)!;
                proc.WaitForExit();
                var reports = Combine(scratch, "reports", "ui");
                if (proc.ExitCode != 0)
                    throw new Exception(File.ReadAllText(Combine(reports, "failed.txt")));
                Expect(File.Exists(Combine(reports, "after-mod-switch.png")), "WebView created a world, changed settings, undid them, and toggled a mod twice");
                return;
            }
            if (benchmark != null)
            {
                while (v.State.Worlds.Count < 10)
                    v.Create("测试 " + v.State.Worlds.Count, 0, v.State.Worlds[0].Setup, new());
                v.Dispose();
                StartupTimes.Run(benchmark, scratch);
                return;
            }
            var framework = v.State.Packages.Single(p => p.Kind == "framework");
            var api = Combine(v.PackagePath(framework.Id), "BepInEx/plugins/OFCM/Rf4.Ofcm.Api.dll");
            Expect(FrameworkImport.ApiVersion(api) == framework.Version, "OFCM API version read without loading the assembly");
            var measured = v.MeasureSpace(new());
            Expect(measured.Unreadable == 0 && measured.PooledSavings == v.State.Worlds.Sum(w => w.Shared) && measured.Reused == 0, "physical IDs match actual reused bytes");
            Real(v);
            Repair(v);
            var dual = v.State.Worlds.Single(x => x.Name == "双端试验");
            var sourceDir = Combine(v.Root, "server-fixture");
            Disk.Write(Combine(sourceDir, "mod.json"), new
            {
                id = "hub.local.server",
                name = "Hub server fixture",
                version = "1.0.0",
                apiVersion = "0.8.0",
                gameVersion = "4.0.25034",
                enabled = true,
                server = new
                {
                    enabled = true,
                    required = false,
                    protocol = "ofcm.mod.v1",
                    runtime = "none",
                    contentFiles = new[] { "server/content/fixture.json" }
                }
            });
            Disk.Write(Combine(sourceDir, "server", "content", "fixture.json"), new
            {
            });
            var addon = v.ImportMod(sourceDir, new());
            var srv = v.Create("仅服务端验证", 2, dual.Setup with
            {
                FrameworkId = "",
                Strict = false,
                Mods = [new(addon.Id)]
            }, new());
            v.CheckWorld(srv.Id, new(), false);
            Expect(!File.Exists(Combine(v.WorldPath(srv.Id), "client", "winhttp.dll")) &&
                File.Exists(Combine(v.WorldPath(srv.Id), "server", "ofcm-mods", "hub.local.server", "mod.json")),
                "server-only environment keeps client clean");
            foreach (var w in v.State.Worlds)
            {
                Standalone.RequireLaunch(b: v.State.Base(w.Setup.BaseId), Combine(v.WorldPath(w.Id), "client"));
                v.ActivateAssets(w, new());
                Expect(v.Index("bases", w.Setup.BaseId).All(f => File.Exists(Disk.Child(Combine(v.WorldPath(w.Id), "client"), f.Path))), "all game files ready in current client");
                Handoff.Check(v, w).GetAwaiter().GetResult();
                LocalServices.Check(v, w).GetAwaiter().GetResult();
            }
        }
        finally { Disk.Remove(GetDirectoryName(source)!, scratch); }
    }
    private static void Repair(Vault v)
    {
        var w = v.State.Worlds.Single(x => x.Name == "双端试验");
        var root = v.WorldPath(w.Id);
        var server = Combine(root, "server");
        var mod = v.State.Package(w.Setup.Mods.Single().PackageId).Mod!;
        string f = Combine(server, "ofcm-mods", mod.Id, "mod.json");
        Seed(server);
        var hash = Disk.Sha(Configuration.Db(root));
        v.CheckWorld(w.Id, new(), false);
        var original = File.ReadAllText(f);
        File.WriteAllText(f, "{}");
        Fails(() => v.CheckWorld(w.Id, new(), false), "mod manifest drift rejected before launch");
        File.WriteAllText(f, original);
        var rogue = Combine(root, "client", "unknown.dll");
        File.WriteAllText(rogue, "fixture");
        Fails(() => v.CheckWorld(w.Id, new(), false), "unmanaged program rejected");
        File.Delete(Combine(server, "bin", "launcher.exe"));
        File.Delete(Combine(server, "config.yaml"));
        v.Repair(w.Id, new());
        v.CheckWorld(w.Id, new(), false);
        Expect(File.Exists(Combine(server, "bin", "launcher.exe")) && !File.Exists(rogue), "recreated managed folders");
        var old = Combine(v.Root, "recovery", v.State.Snapshots.Last().Id, "client", "unknown.dll");
        Expect(File.ReadAllText(old) == "fixture", "unrecognized files retained in recovery");
        Expect(Disk.Sha(Configuration.Db(root)) == hash, "repair preserved SQLite progress");
        v.CheckBackup(v.State.Backups.Last().Id, new());
        Expect(v.State.Backups.Last().WorldId == w.Id, "repair backed up progress despite missing YAML");
    }
}
