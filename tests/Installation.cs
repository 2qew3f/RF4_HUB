using System.IO.Compression;
using Rf4Hub;
using static Rf4Hub.Guard;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private static void CheckBuildSelection()
    {
        var legacy = Vault.PreviewBaseline;
        var complete = legacy with
        {
            Commit = new string('b', 40), Api = Vault.WaterApi,
            Release = legacy.Release! with
            {
                Preview = false, Tag = "v1.0.0", Interop = new(44, 77, new string('c', 64))
            }
        };
        var higher = legacy with
        {
            Commit = new string('a', 40), Release = legacy.Release! with { Preview = false, Tag = "v2.0.0" }
        };
        var catalog = new BuildCatalog([], [], [higher, complete], true);
        BuildRevision Pick(bool manual, bool water = false) =>
            catalog.Pick("latest", "framework", null, paired: false, needsWater: water, manual: manual);
        Expect(Pick(false) == complete && Pick(true) == higher && Pick(true, true) == complete,
            "prefer a complete release unless manual materials are selected, respecting water requirements");
        Expect(catalog.Pick(higher.Commit, "framework", null, false, true, false) == higher,
            "water compatibility cannot override an explicit commit");
        Fails(() => catalog.Pick(higher.Commit, "enhanced", "v9.9.9", false, false, false),
            "explicit revisions must support the requested stock tag");
    }

    private void CheckReleaseAssets()
    {
        var root = Combine(temp, "asset-selection");
        var bundle = Combine(root, "components");
        var bundled = Combine(bundle, "ofcm", OfcmRelease.Player);
        var file = Put(bundle, "ofcm/" + OfcmRelease.Player, "good");
        var player = new OfcmFile(1, file.Bytes, file.Sha256);
        var release = new OfcmRelease("v1.0.0", false, player, new(2, 10, "overlay"),
            Server: new(3, 10, "server"), Interop: new(4, 10, "interop"));
        var assets = new ReleaseAssets(root, bundle, release);
        var cache = assets.ReleasePath(player);
        Directory.CreateDirectory(GetDirectoryName(cache)!);
        File.Copy(bundled, cache);
        var local = new Work(internet: false);
        Expect(assets.LocalAsset(player, local) == bundled, "prefer matching bundled OFCM assets over downloads");
        File.WriteAllText(bundled, "fake");
        Expect(assets.LocalAsset(player) == bundled && assets.LocalAsset(player, local) == cache,
            "size-only hints never replace digest verification during review");
        File.WriteAllText(cache, "fake");
        Expect(!assets.Verified(player, local), "reject both local copies after same-size corruption");
    }

    private static void CheckInstallRunner()
    {
        var revision = Vault.Fallback;
        var stock = new Package("stock", "server", revision.Stock, "", "digest", 1, "", revision.Game);
        var catalog = new BuildCatalog([stock], [], [], false);
        var calls = new List<string>();
        var runner = new InstallRunner(() => catalog, _ => stock,
            (_, _) => throw new InvalidOperationException("Unexpected release"),
            (commit, source, work) =>
            {
                Fails(work.RequireInternet, "a networked server build cannot grant a cached client network access");
                calls.Add(commit + source);
                return Task.FromResult(stock with { Kind = "framework", Id = "client" });
            },
            (_, _) => throw new InvalidOperationException("Unexpected import"),
            (_, _) => throw new InvalidOperationException("Unexpected download"),
            (id, locked, work) =>
            {
                work.RequireInternet();
                calls.Add(id + locked.Commit);
                return Task.FromResult(stock with { Kind = "enhanced", Id = "enhanced" });
            },
            (_, _) => throw new InvalidOperationException("Unexpected mod"));
        var setup = new Setup("base", Vault.ServerIntent, Vault.ClientIntent, "CN", "info", []);
        var server = new InstallStep(Vault.ServerIntent, "", "", Revision: revision, BuildOnline: true);
        var plan = new ChangeSet(setup, [], [], [], [], 0, 0, false, [
            new("tool", "Go", ""), new(Vault.ClientIntent, "", "", Source: "input", Revision: revision),
            new(Vault.StockIntent + stock.Version, "", "", PackageId: stock.Id, Digest: stock.Digest), server
        ]);
        Setup Run(ChangeSet p) => runner.Run(p, revision.Game, new()).GetAwaiter().GetResult();
        var result = Run(plan);
        Expect(calls.SequenceEqual([revision.Commit + "input", stock.Id + revision.Commit]) &&
            result is { FrameworkId: "client", ServerId: "enhanced" } && result.ServerRevision == revision.Commit,
            "runner skips tool hints and supplies the reviewed stock id and revision to the build");
        Fails(() => Run(plan with { Steps = [server] }), "retry cannot reuse a previous run's stock id");
    }

    private void CheckServerSourceBuild()
    {
        var revision = Vault.PreviewBaseline;
        var root = Combine(temp, "build-sequence");
        var overlay = Combine(root, "source", "server", "overlay");
        Disk.Write(Combine(overlay, "upstream.lock.json"), new
        {
            repository = "https://github.com/OpenFisherCommunity/rf4_server_simulator",
            patch = "patches/core.patch", files = "files", stableRelease = revision.Stock,
            commit = revision.Simulator, gameClientVersion = revision.Game, goVersion = revision.Go
        });
        Put(overlay, "files/extra.txt", "source");
        var zip = Combine(root, "overlay.zip");
        ZipFile.CreateFromDirectory(Combine(root, "source"), zip);
        var calls = new List<string[]>();
        string Build(string head)
        {
            var stage = Directory.CreateDirectory(Combine(root, NewId())).FullName;
            var build = new ServerSourceBuild(stage, Combine(stage, "log"),
                (tool, _, _) => Task.FromResult(Combine(stage, GetFileName(tool.Entry))),
                start =>
                {
                    var args = start.ArgumentList.ToArray();
                    calls.Add(args);
                    var output = args[0] switch
                    {
                        "version" => "go version go1.27.3 windows/amd64",
                        "rev-parse" => head,
                        _ => ""
                    };
                    return Task.FromResult((0, output, ""));
                }, () => Task.FromResult(zip), target =>
                {
                    calls.Add(["deploy"]);
                    Put(target, "rf4ss-core.json", "old");
                    Put(target, "rf4ss-compatibility.json", "old");
                });
            return build.Compile(revision, null, new()).GetAwaiter().GetResult();
        }
        Fails(() => Build("wrong"), "mismatched Git checkout stops the source build");
        Expect(calls.Last()[0] == "rev-parse", "no patch or stock deployment before commit verification");
        calls.Clear();
        var result = Build(revision.Simulator);
        Expect(!File.Exists(Combine(result, "rf4ss-core.json")) &&
            !File.Exists(Combine(result, "rf4ss-compatibility.json")), "discard donor identity after source builds");
        Expect(calls.Select(a => a[0]).SequenceEqual(["version", "init", "fetch", "-c", "rev-parse", "apply",
            "apply", "test", "deploy", "build", "build", "build", "build"]) &&
            calls[2][^1] == revision.Simulator && calls[5].Contains("--check") && !calls[6].Contains("--check") &&
            File.Exists(Combine(GetDirectoryName(result)!, "sim", "extra.txt")) &&
            calls.TakeLast(4).All(a => a.Contains(Vault.ServerFlags(revision))) &&
            calls.TakeLast(4).Select(a => a[^1]).SequenceEqual(["./cmd/ofcm-gateway", "./cmd/ofcm-gameserver",
                "./cmd/seed", "./cmd/admin"]), "verify pinned simulator, preflight patch, test, then build all four services");
    }

    private void CheckInstallBoundary()
    {
        using var requests = new NoRequests();
        using var http = new HttpClient(requests);
        using var v = new Vault(Combine(temp, "install-selection")) { RevisionFeed = http, ServerFeed = http };
        var setup = Prepare(v);
        var first = Vault.Fallback with { Commit = new string('1', 40) };
        var pair = Vault.Fallback with { Commit = new string('2', 40) };
        v.State.OfcmChecked = Now();
        v.State.Revisions.AddRange([first, pair]);
        Package Client(BuildRevision r) => v.State.Package(setup.FrameworkId) with
        {
            Id = NewId(), Source = r.Commit, Version = r.Api, ClientFeatures = Vault.Client09
        };
        var client = Client(pair);
        var server = v.State.Package(setup.ServerId) with
        {
            Id = NewId(), Kind = "enhanced", Source = pair.Commit, Version = pair.ServerVersion, ServerApi = pair.Api
        };
        v.State.Packages.AddRange([Client(first), client, server]);
        var both = setup with
        {
            FrameworkId = Vault.ClientIntent, ServerId = Vault.ServerIntent,
            ClientRevision = "latest", ServerRevision = "latest", StockTag = pair.Stock
        };
        ChangeSet Preview(Setup draft) => v.PreviewInstall(draft, null, null, new()).GetAwaiter().GetResult();
        Setup Apply(ChangeSet plan) => v.Provision(plan, null, new(internet: false)).GetAwaiter().GetResult();
        var frozen = Preview(both);
        Expect(frozen.Blocks.Count == 0 && !frozen.RequiresNetwork &&
            frozen.Steps is [{ Key: Vault.ClientIntent } a, { Key: Vault.ServerIntent } b] &&
            a.Revision == pair && b.Revision == pair && b.Digest == server.Digest && b.ResourceTag == pair.Stock,
            "paired latest prefers a complete installed pair over a higher ranked client");
        var separate = Preview(both with { ClientRevision = first.Commit });
        Expect(separate.Steps![0].Revision == first && separate.Steps[1].Revision == pair,
            "explicit client pin disables paired selection");
        v.State.Revisions[1] = pair with { Date = "later", Title = "updated label" };
        v.Commit();
        v.Reload();
        var resolved = Apply(frozen);
        Expect(resolved.ServerId == server.Id && resolved.FrameworkId == client.Id &&
            resolved.ClientRevision == pair.Commit && resolved.ServerRevision == pair.Commit,
            "display-only revision changes survive reload without unlocking the selection");
        v.State.Revisions[1] = pair with { Stock = "v8.8.8" };
        Fails(() => Apply(frozen), "same commit with different resource version invalidates review");
        v.Reload();
        var index = v.State.Packages.FindIndex(p => p.Id == server.Id);
        v.State.Packages[index] = server with { Digest = "changed" };
        Fails(() => Apply(frozen), "changed enhanced package digest invalidates review");
        v.Reload();
        v.State.Packages.RemoveAll(p => p.Id == server.Id);
        var stock = v.State.Package(setup.ServerId) with { Id = NewId(), Version = pair.Stock };
        v.State.Packages.Add(stock);
        var source = Preview(both with { FrameworkId = "", ServerRevision = pair.Commit });
        Expect(source.RequiresNetwork && source.Steps![0].PackageId == stock.Id &&
            source.Steps[^1] is { Key: Vault.ServerIntent, BuildOnline: true } &&
            source.Steps.Any(s => s.Key == "tool" && s.Label.StartsWith("Go ")) &&
            source.Temporary >= Vault.BuildSpace, "source build stages stock before tools and advertises network and space");
        Fails(() => Apply(source), "local-only confirmation cannot start a source build");
        v.Reload();
        using var stop = new CancellationTokenSource();
        var progress = new List<string>();
        var work = new Work(p => { progress.Add(p.Stage); stop.Cancel(); }, stop.Token, internet: false);
        try { v.Provision(frozen, null, work).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            Expect(progress.Count == 1 && requests.Count == 0 && v.State.Worlds.Count == 0 &&
                Apply(frozen).ServerId == server.Id, "cancel between steps and retry offline without creating an environment");
            return;
        }
        throw new InvalidOperationException("Provision ignored cancellation");
    }
}
