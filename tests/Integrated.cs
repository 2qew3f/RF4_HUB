using Rf4Hub;
using static Scenarios;
using static Rf4Hub.Guard;
using static System.IO.Path;

internal sealed partial class Offline
{
    // Use the complete extracted distribution and a fresh scratch library. No
    // network, snapshots of a user's installation or game processes are needed.
    internal static async Task CheckIntegrated(string scratch, string app, string flavor)
    {
        var root = GetFullPath(scratch);
        app = Disk.Input(app);
        Require(GetFileName(root).StartsWith("hub-check-") && !Path.Exists(root) &&
            !Disk.Inside(app, root) && flavor is "hub" or "hub-mod", "需要全新的隔离测试库。");
        var enhanced = flavor == "hub-mod";
        var local = new Work(internet:false);
        Vault Open() => new(root, distributionRoot:app) { CompatibilityBin = Combine(app, "compatibility", "bin") };
        string id;
        using (var v = Open())
        {
            Expect(v.BundleServer != null && (v.BundleRevision != null) == enhanced && v.BundleError == null,
                "distribution metadata registered on first open");
            var setup = Prepare(v);
            v.State.Packages.Clear();
            var game = v.State.Bases[0] = v.State.Bases[0] with { Channel = Standalone.Channel, Proof = Standalone.Proof };
            v.Commit();
            var plan = v.ReviewFirstPlay(game.Id, null, local);
            Expect(plan.Server is { Local:true, Kind:"bundled" } && plan.Server.Tag == v.BundleServer!.Tag &&
                plan.Enhanced == v.BundleRevision?.Release?.Tag, "first play selects the supplied local build");
            var world = await v.PrepareFirstPlay(plan, "Integrated", false, local);
            id = world.Id;
            Expect((await v.PrepareFirstPlay(plan, "Integrated", false, local)).Id == id,
                "repeating the first-play request is safe");
            var stock = v.State.Packages.Single(p => p.Kind == "server");
            var server = v.State.Package(world.Setup.ServerId);
            var folder = v.WorldPath(id);
            Expect(stock.Version == v.BundleServer!.Tag && stock.Host == v.BundleServer.Host &&
                server.Kind == (enhanced ? "enhanced" : "server") && world.Setup.HasClient == enhanced &&
                !world.Setup.Mods.Any() && !Directory.EnumerateFiles(Combine(root, "downloads")).Any(),
                "no remote artifacts, compilers or unrequested mods");
            v.CheckWorld(id, local, true);
            if (enhanced)
            {
                var revision = v.BundleRevision!;
                var client = v.State.Package(world.Setup.FrameworkId);
                var interop = Combine(folder, "client", "BepInEx", "interop");
                Expect(client.ClientArchive == revision.Release!.Client.Sha256 &&
                    server.Pair?.ServerSha256 == revision.Release.Server!.Sha256 &&
                    server.Pair.ResourceTag == stock.Version && server.Pair.Simulator == revision.Simulator &&
                    server.Pair.Overlay == revision.Commit && server.Host == revision.Host &&
                    Directory.GetFiles(interop, "*.dll").Select(GetFileName).ToHashSet().SetEquals(InteropBundle.Runtime) &&
                    File.Exists(Combine(folder, "server", "ofcm-install.json")),
                    $"client, server and {InteropBundle.Runtime.Length} runtime assemblies verified");
                var plain = new Setup(setup.BaseId, stock.Id, "", "CN", "info", []);
                v.Change(id, plain, local);
                v.CheckWorld(id, local, true);
                Expect(!File.Exists(Combine(folder, "client", "winhttp.dll")) &&
                    !File.Exists(Combine(folder, "server", "ofcm-install.json")), "return to pure mode");
                v.Change(id, world.Setup, local);
                v.CheckWorld(id, local, true);
            }
            else Expect(!Directory.Exists(Combine(app, "components", "ofcm")) &&
                !File.Exists(Combine(folder, "client", "winhttp.dll")), "pure package has no OFCM installation");
        }
        using var reopened = Open();
        reopened.CheckWorld(id, local, true);
        Expect(reopened.BundleError == null && reopened.State.Worlds.Count == 1 &&
            reopened.State.World(id).Setup.HasClient == enhanced &&
            reopened.State.Releases.Count(r => r.Tag == reopened.BundleServer!.Tag) == 1,
            "reopening the library keeps the selected game and release");
        Console.WriteLine("Verified " + flavor + " in " + root);
    }
}
