using System.IO.Compression;
using System.Text.Json;
using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private void CheckCore()
    {
        var source = Combine(temp, "core-files");
        var tag = "v9.8.7";
        var commit = new string('a',40);
        const string game = "4.0.25034";
        foreach (var name in ServerManifest.CoreFiles) Put(source, name, "fixture");
        Disk.Write(Combine(source, "rf4ss-build.json"), new { schema=1, component="rf4ss", channel="stable", game, version=tag, commit });
        Disk.Write(Combine(source, "version.json"), new { schema=1, stable=new { version=tag } });
        var files = ServerManifest.CoreFiles.ToDictionary(x => x, x => Disk.Sha(Combine(source,x)));
        Disk.Write(Combine(source, "rf4ss-core.json"), new { schema=1, platform="windows-amd64", layout="hub-core-v1",
            requires=new[]{"local-identity","hub-supervisor"}, files });
        var zip = Combine(temp, $"RF4SS-Core-{tag}-game-{game}-{commit}.zip");
        ZipFile.CreateFromDirectory(source, zip);
        using var feed = new ServerListing();
        using var client = new HttpClient(feed);
        var bundle = Combine(temp, "core-bundle");
        var bin = Environment.GetEnvironmentVariable("RF4HUB_CORE_BIN");
        using var v = new Vault(Combine(temp,"core-import")) { ServerFeed=client, BundleFolder=bundle,
            CompatibilityBin=bin ?? Combine(temp,"no-helper") };
        var legacy = Combine(bundle, $"rf4_server_simulator-{tag}-windows-amd64.zip");
        ServerFixture(legacy);
        using (var archive = ZipFile.Open(legacy,ZipArchiveMode.Update))
            archive.CreateEntryFromFile(Combine(source,"rf4ss-build.json"), "bundle/rf4ss-build.json");
        object Asset(string path, int id) => new { name=GetFileName(path), digest="sha256:"+Disk.Sha(path), size=new FileInfo(path).Length, id };
        void List(params object[] assets)
        {
            feed.Json = JsonSerializer.Serialize(new[] { new { tag_name=tag, prerelease=false, draft=false, body="", assets } });
            v.Releases(new()).GetAwaiter().GetResult();
        }
        var a = Asset(zip, 1);
        var b = Asset(legacy, 2);
        List(b, a, new { name = GetFileName(zip) + ".sha256", id = 3, size = 65, digest = "sha256:" + new string('c', 64) });
        var rel = v.State.Releases.Single(r => r.Tag == tag);
        Expect(rel.CoreCommit == commit && rel.GameVersion == game && rel.Standalone?.Sha256 == Disk.Sha(legacy),
            "core wins independent of notes or asset ordering");
        List(a,b);
        Fails(() => List(a,a), "ambiguous core release rejected");
        Fails(() => List(b), "known core cannot silently downgrade to legacy");
        ServerManifest.VerifyCore(source, rel, new());
        Fails(() => ServerManifest.VerifyCore(source, rel with { CoreCommit=new string('b',40) }, new()), "mismatched core identity");
        Put(source,"certs/server.key","foreign");
        Fails(() => ServerManifest.VerifyCore(source, rel, new()), "deployment secret in core rejected");
        File.Delete(Combine(source,"certs","server.key"));
        File.AppendAllText(Combine(source,"bin","admin.exe"), "changed");
        Fails(() => ServerManifest.VerifyCore(source, rel, new()), "modified core executable rejected");
        var fallback = v.CheckServer(rel, new());
        Expect(fallback is { Local:true, Kind:"bundled" } && fallback.ResourceHash == Disk.Sha(legacy),
            "legacy archive remains usable offline");
        Expect(v.InstallServer(fallback,new(internet:false)).GetAwaiter().GetResult().Version == tag,
            "legacy import rechecks build identity");
        var localCore = ServerLocalRelease.Read(zip, new());
        Expect(localCore is { Tag: var localTag, CoreCommit: var localCommit, GameVersion: var localGame } &&
            localTag == tag && localCommit == commit && localGame == game,
            "unlisted local RF4SS Core ReleaseZip is identified from its build metadata");
        var brokenBuild = Combine(temp, "broken-rf4ss-build.zip");
        using (var stream = File.Create(brokenBuild))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(archive.CreateEntry("rf4ss-build.json").Open()))
            writer.Write("{");
        Fails(() => ServerLocalRelease.Read(brokenBuild, new()), "malformed local RF4SS build metadata is rejected");
        if (bin == null) return;
        var real = Environment.GetEnvironmentVariable("RF4HUB_CORE_ZIP");
        if (real != null)
        {
            using var archive = ZipFile.OpenRead(real);
            using var stream = archive.GetEntry("rf4ss-build.json")!.Open();
            var build = JsonSerializer.Deserialize<JsonElement>(stream);
            tag = build.GetProperty("version").GetString()!;
            zip = real;
        }
        using var fresh = new Vault(Combine(temp,"core-fresh")) { ServerFeed=client, CompatibilityBin=bin };
        feed.Json = JsonSerializer.Serialize(new[] { new { tag_name=tag, prerelease=Vault.PreviewTag(tag), draft=false,
            body="", assets=new[] { Asset(zip,3) } } });
        feed.Files[3] = zip;
        fresh.Releases(new(), Vault.PreviewTag(tag)).GetAwaiter().GetResult();
        var first = fresh.Download(tag,new()).GetAwaiter().GetResult();
        var root = fresh.PackagePath(first.Id);
        Expect(first.Source == "core:"+Disk.Sha(zip) && File.Exists(Combine(root,"certs","server.key")) &&
            File.Exists(Combine(root,"bin","join.json")) && !File.Exists(Combine(root,"bin","join.exe")) &&
            fresh.ImportServer(zip,new(internet:false)).Id == first.Id, "keyless core installs once with a local identity");
        if (real != null)
        {
            var setup = Prepare(fresh);
            var world = fresh.Create("Core installation", 0, new Setup(setup.BaseId,first.Id,"","CN","info",[]),new(internet:false));
            fresh.BindLogin(world, Combine(fresh.WorldPath(world.Id), "server"));
            Handoff.Check(fresh, world, Combine(bin,"launcher.exe")).GetAwaiter().GetResult();
        }
    }
}
