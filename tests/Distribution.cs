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
        string? interop, string? coreListing)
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
        void Listing(string file, string sidecar)
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Asset(file)));
            var manifest = doc.RootElement.GetProperty("assets").EnumerateArray()
                .Single(a => a.GetProperty("name").GetString() == sidecar);
            feed.Json = "[" + doc.RootElement.GetRawText() + "]";
            feed.Files[manifest.GetProperty("id").GetInt64()] = Asset(sidecar);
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
        Cache(release.Server!, OfcmRelease.ServerBinary);
        if (interop != null) Cache(release.Client, OfcmRelease.Player);
        if (coreListing != null)
        {
            Listing(coreListing, "rf4ss-compatibility.json");
            await v.Releases(new(), true);
        }
        var stock = v.ImportServer(GetFullPath(stockZip), local);
        if (coreListing != null) Expect(stock.Host?.Resources == r.Host!.Resources && stock.Host != null,
            "published RF4SS contract and embedded Core inventory match the selected resources");
        var plain = Prepare(v) with { ServerId=stock.Id, FrameworkId="" };
        var request = plain with { ServerId=Vault.ServerIntent, ServerRevision="latest", StockTag=stock.Version,
            FrameworkId=interop == null ? "" : Vault.ClientIntent, ClientRevision=interop == null ? "" : "latest" };
        var plan = await v.PreviewInstall(request, null, interop == null ? null : GetFullPath(interop), local);
        Require(plan.Blocks.Count == 0, string.Join(" / ", plan.Blocks));
        Expect(!plan.RequiresNetwork && plan.Steps!.All(s => !s.BuildOnline && s.Key != "tool"),
            "offline plan uses only cached distributions and verified local inputs");
        var resolved = await v.Provision(plan, null, local);
        var server = v.State.Package(resolved.ServerId);
        Expect(server.Pair?.ResourceTag == stock.Version && server.Pair.Simulator == r.Simulator &&
            server.Pair.Overlay == r.Commit && server.Host == r.Host && server.ServerApi == r.Api,
            "installed identity belongs to the published processes, independent of the resource donor");
        Console.WriteLine($"RF4SS resources {stock.Version} / compiled {r.Simulator} / OFCM {r.Commit} / API {r.Api}");
        var world = v.Create("Distribution", 0, plain, local);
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
            Expect(cfg.Contains("UpdateInteropAssemblies = false") &&
                File.Exists(Combine(folder, "client", "BepInEx", "interop", "Assembly-CSharp.dll")) &&
                File.Exists(Combine(folder, "client", "BepInEx", "core", "BepInEx.Unity.IL2CPP.dll")) &&
                !Directory.EnumerateFiles(folder, "global-metadata.dat", SearchOption.AllDirectories).Any(),
                "player framework and interop deployed without game metadata or automatic regeneration");
        }
        v.Change(world.Id, plain, local);
        v.CheckWorld(world.Id, local, true);
        Expect(!File.Exists(receipt) && !File.Exists(Combine(folder, "server", OfcmRelease.Contract)) &&
            (!File.Exists(identity) || Disk.Read<JsonElement>(identity).GetProperty("version").GetString() == stock.Version),
            "return to the original service removes overlay identities");
        v.Reload();
        var reuse = await v.PreviewInstall(request, world.Id, null, local);
        Expect(reuse.Blocks.Count == 0 && !reuse.RequiresNetwork && reuse.Steps!.All(s => s.Action == "已就绪") &&
            (await v.Provision(reuse, world.Id, local)).ServerId == server.Id, "restart reuses the exact pair with no tools or network");
        Console.WriteLine("Verified distribution in " + root);
    }
}
