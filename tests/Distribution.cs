using System.Text.Json;
using Rf4Hub;
using static Scenarios;
using static Rf4Hub.Guard;
using static System.IO.Path;

internal sealed partial class Offline
{
    // Replay an actual GitHub release listing and its original assets without
    // granting permission to download tools, launch a game or touch a real library.
    internal static async Task CheckDistribution(string scratch, string assets, string stockZip,
        string? interop, string? coreListing, string? game)
    {
        var root = GetFullPath(scratch);
        Require(GetFileName(root).StartsWith("hub-check-") && !Path.Exists(root), "需要全新的隔离测试库。");
        using var feed = new ServerListing();
        using var client = new HttpClient(feed);
        var helpers = Environment.GetEnvironmentVariable("RF4HUB_CORE_BIN");
        using var v = new Vault(root) { RevisionFeed = client, ServerFeed = client,
            CompatibilityBin = helpers ?? Combine(root, "no-helpers") };
        var local = new Work(internet:false);
        string Asset(string name) => Combine(GetFullPath(assets), name);
        bool Listing(string file, string sidecar)
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Asset(file)));
            var manifest = doc.RootElement.GetProperty("assets").EnumerateArray()
                .Single(a => a.GetProperty("name").GetString() == sidecar);
            feed.Json = "[" + doc.RootElement.GetRawText() + "]";
            feed.Files[manifest.GetProperty("id").GetInt64()] = Asset(sidecar);
            return doc.RootElement.GetProperty("prerelease").GetBoolean();
        }
        Listing("ofcm-release.json", OfcmRelease.Contract);
        Expect(await v.Discover(new()) == 1, "release contract discovered without a source checkout");
        var r = v.Builds().Single(x => x.Release?.Server != null);
        var release = r.Release!;
        void Cache(OfcmFile file, string name)
        {
            var source = Asset(name);
            Require(new FileInfo(source).Length == file.Bytes && Disk.Sha(source) == file.Sha256, name);
            File.Copy(source, Combine(root, "downloads", file.Sha256 + ".zip"));
        }
        var automatic = interop == "auto";
        if (automatic)
        {
            Require(release.Interop != null, "需要带有 interop 的预览版。");
            foreach (var name in new[] { OfcmRelease.Player, OfcmRelease.InteropName, OfcmRelease.ServerBinary })
                feed.Downloads.Add($"https://github.com/OpenFisherCommunity/OFCM/releases/download/{release.Tag}/{name}", Asset(name));
        }
        else
        {
            Cache(release.Server!, OfcmRelease.ServerBinary);
            if (interop != null) Cache(release.Client, OfcmRelease.Player);
        }
        if (coreListing == "-") coreListing = null;
        if (coreListing != null)
        {
            var preview = Listing(coreListing, "rf4ss-compatibility.json");
            await v.Releases(new(), preview);
        }
        var stock = v.ImportServer(GetFullPath(stockZip), local);
        if (coreListing != null) Expect(stock.Host?.Resources == r.Host!.Resources && stock.Host != null,
            "published RF4SS contract and embedded Core inventory match the selected resources");
        Setup plain;
        if (game == null)
        {
            plain = Prepare(v) with { ServerId=stock.Id, FrameworkId="" };
            v.State.Packages.RemoveAll(p => p.Id != stock.Id);
            v.Commit();
        }
        else
        {
            var scan = v.Scan(GetFullPath(game), false, null, local);
            Require(scan.Verdict == "package" && scan.LinkableBytes > 0, "需要纯净的独立版测试副本。");
            var imported = v.ImportBase(scan, local, true);
            plain = new(imported.Id, stock.Id, "", "CN", "info", []);
        }
        var world = v.Create("Distribution", 0, plain, local);
        Expect(!v.HasLocalClient(), "clean library has no discoverable client runtime");
        var request = plain with { ServerId=Vault.ServerIntent, ServerRevision="latest", StockTag=stock.Version,
            FrameworkId=interop == null ? "" : Vault.ClientIntent, ClientRevision=interop == null ? "" : "latest" };
        if (automatic && v.BundledMods().Any())
            request = request with { Mods=[new(Vault.ModIntent+"community.ofcm.remote-shop"), new(Vault.ModIntent+"community.ofcm.skip-intro")] };
        var plan = await v.PreviewInstall(request, world.Id, interop == null || automatic ? null : GetFullPath(interop), local);
        Require(plan.Blocks.Count == 0, string.Join(" / ", plan.Blocks));
        Expect(plan.Steps!.All(s => !s.BuildOnline && s.Key != "tool") && feed.Requested.Count == 0,
            "planning requires no downloads, source checkout or compilers");
        if (automatic)
        {
            var expected = release.Client.Bytes + release.Interop!.Bytes + release.Server!.Bytes;
            var clientOnly = await v.PreviewInstall(plain with { FrameworkId=Vault.ClientIntent, ClientRevision="latest" },
                world.Id, null, local);
            var serverOnly = await v.PreviewInstall(request with { FrameworkId="", ClientRevision="", Mods=[] },
                world.Id, null, local);
            Expect(plan.RequiresNetwork && plan.Steps!.Sum(s => s.Bytes) == expected &&
                clientOnly.Blocks.Count == 0 && clientOnly.Steps!.Single().Bytes == expected - release.Server.Bytes &&
                serverOnly.Blocks.Count == 0 && serverOnly.Steps!.Sum(s => s.Bytes) == release.Server.Bytes,
                $"clean installs charge exactly the selected assets ({expected} bytes for both sides)");
            Fails(() => v.Provision(plan, world.Id, local).GetAwaiter().GetResult(),
                "declining the network confirmation leaves the clean installation untouched");
            Expect(feed.Requested.Count == 0 && v.State.Packages.All(p => p.Kind == "server"),
                "no implicit client runtime or build tools");
        }
        else Expect(!plan.RequiresNetwork, "offline plan uses verified local inputs");
        var resolved = await v.Provision(plan, world.Id, automatic ? new Work() : local);
        if (automatic) Expect(feed.Requested.Count == 3 &&
            feed.Requested.ToHashSet().SetEquals([OfcmRelease.Player, OfcmRelease.InteropName, OfcmRelease.ServerBinary]) &&
            resolved.ClientRevision == r.Commit && resolved.ServerRevision == r.Commit,
            "exactly three published archives, no local picker and no compiler");
        var server = v.State.Package(resolved.ServerId);
        Expect(server.Pair?.ResourceTag == stock.Version && server.Pair.Simulator == r.Simulator &&
            server.Pair.Overlay == r.Commit && server.Host == r.Host && server.ServerApi == r.Api,
            "installed identity belongs to the published processes, independent of the resource donor");
        Console.WriteLine($"RF4SS resources {stock.Version} / compiled {r.Simulator} / OFCM {r.Commit} / API {r.Api}");
        v.Change(world.Id, resolved, local);
        v.CheckWorld(world.Id, local, true);
        var folder = v.WorldPath(world.Id);
        var identity = Combine(folder, "server", "rf4ss-build.json");
        var receipt = Combine(folder, "server", "ofcm-install.json");
        Expect(Disk.Read<JsonElement>(identity).GetProperty("commit").GetString() == r.Simulator &&
            Disk.Read<ServerPair>(receipt) == server.Pair, "world switch carries the exact binary identity and receipt");
        if (interop != null)
        {
            var cfg = File.ReadAllText(Combine(folder, "client", "BepInEx", "config", "BepInEx.cfg"));
            var installed = Combine(folder, "client", "BepInEx", "interop");
            if (release.Interop != null)
                Expect(Directory.GetFiles(installed, "*.dll").Select(GetFileName).ToHashSet().SetEquals(InteropBundle.Runtime) &&
                    v.State.Package(resolved.FrameworkId).ClientArchive == release.Client.Sha256,
                    "all reviewed assemblies and the original player archive receipt");
            Expect(cfg.Contains("UpdateInteropAssemblies = false") &&
                File.Exists(Combine(folder, "client", "BepInEx", "interop", "Assembly-CSharp.dll")) &&
                File.Exists(Combine(folder, "client", "BepInEx", "core", "BepInEx.Unity.IL2CPP.dll")) &&
                !Directory.EnumerateFiles(folder, "global-metadata.dat", SearchOption.AllDirectories).Any(),
                "player framework and interop deployed without game metadata or automatic regeneration");
        }
        v.Change(world.Id, plain, local);
        v.CheckWorld(world.Id, local, true);
        Expect(!File.Exists(Combine(folder, "client", "winhttp.dll")) && !File.Exists(receipt) &&
            !File.Exists(Combine(folder, "server", OfcmRelease.Contract)) &&
            (!File.Exists(identity) || Disk.Read<JsonElement>(identity).GetProperty("version").GetString() == stock.Version),
            "return to the original service removes overlay identities");
        v.Reload();
        var reuse = await v.PreviewInstall(request, world.Id, null, local);
        Expect(reuse.Blocks.Count == 0 && !reuse.RequiresNetwork && reuse.Steps!.All(s => s.Action == "已就绪") &&
            (await v.Provision(reuse, world.Id, local)).ServerId == server.Id, "restart reuses the exact pair with no tools or network");
        Console.WriteLine("Verified distribution in " + root);
    }
}
