using Rf4Hub;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private void PresentationUpdates(Vault vault)
    {
        const string id = "sample.gear";
        const string provider = "community.ofcm.content-foundation";
        var block = Mod(vault, provider);
        Package Revision(string change)
        {
            var dir = Combine(temp, "gear-revisions", change);
            var first = change == "original";
            var files = new[] { "gear.json" };
            Disk.Write(Combine(dir, "mod.json"), new {
                id, version = change, apiVersion = Vault.OfcmVersion, dependencies = new[]{ provider },
                client = new { enabled = true, contentProvider = provider, runtime = "declarative", contentFiles = files,
                    capabilities = first ? new[] { "content.items" } : new[] { "content.items", "content.assets" } },
                server = new { enabled = true, runtime = "none", contentFiles = files }
            });
            var content = new List<object>();
            var assets = new List<string>();
            var properties = new Dictionary<string,string> { ["slot"] = "reel" };
            if (!first)
            {
                assets.Add(id + ".mesh");
                assets.Add(id + ".icon");
                properties["previewModel"] = assets[0];
                properties[change == "wrongslot" ? "previewEffect" : "shopIcon"] = assets[1];
                properties["manufacturer"] = "New metalworks";
                var file = Put(dir, "assets/gear.bundle", "local test payload");
                content.Add(new {
                    kind = "asset", id = assets[0], assetKind = "ItemModel",
                    bundleFile = file.Path, assetPath = "reel.prefab",
                    properties = new { sha256 = change == "corrupt" ? new string('a',64) : file.Sha256, unityVersion = "2022.3" }
                });
                content.Add(new {
                    kind = "asset", id = assets[1], assetKind = "ItemIcon",
                    bundleFile = file.Path, assetPath = "reel.asset",
                    properties = new { sha256 = file.Sha256, unityVersion = "2022.3" }
                });
            }
            content.Add(new {
                kind = "item", id = id + ".reel", systemId = id + ".reel", templateSystemId = "spin",
                categoryId = 6, configFields = new { power = change == "stats" ? "9" : "1" }, properties, assetIds = assets
            });
            if (change != "removed")
                content.Add(new {
                    kind = "item", id = id + ".spool", systemId = id + ".spool",
                    templateSystemId = "spool", categoryId = 8, properties = new { installedIn = id + ".reel" }
                });
            Disk.Write(Combine(dir,"gear.json"), new { content });
            return vault.ImportMod(dir,new());
        }
        var original = Revision("original");
        var setup = new Setup("","","","","", [new(block.Id),new(original.Id)]);
        bool Retired(string name, bool providerEnabled = true) => vault.Retiring(setup, setup with {
            Mods = [new(block.Id,providerEnabled),new(Revision(name).Id)]
        }, vault.State.Package).Contains(id);
        Expect(!Retired("visual"), "presentation-only update preserves the equipment contract");
        foreach (var change in new[] { "stats", "removed", "corrupt", "wrongslot" })
            Expect(Retired(change), "unproven equipment replacement: " + change);
        Expect(Retired("disabled",false), "a pack cannot outlive its content provider");
    }

    private void ContentLifecycle()
    {
        using var v = new Vault(Combine(temp, "content-life"));
        var stock = Prepare(v);
        PresentationUpdates(v);
        var provider = Mod(v, "fixture.provider");
        var pack = Combine(temp, "provider-pack");
        Put(pack, "items.json", "{}");
        void Manifest(string[] deps) => Disk.Write(Combine(pack, "mod.json"), new
        {
            id = "fixture.pack", version = "1", apiVersion = Vault.OfcmVersion, dependencies = deps,
            client = new { runtime = "declarative", contentProvider = "fixture.provider", contentFiles = new[] { "items.json" } }
        });
        Manifest([]);
        Fails(() => v.ImportMod(pack, new()), "content provider must be a direct dependency");
        Manifest(["fixture.provider"]);
        var dependent = v.ImportMod(pack, new());
        var plan = v.Plan(stock with { Mods = [new(provider.Id), new(dependent.Id)] });
        Expect(plan.Blocks.Any(b => b.Contains("contentProvider")), "a matching API version alone cannot host providers");
        using var key = ECDsa.Create();
        var request = new CertificateRequest("CN=offline", key, HashAlgorithmName.SHA256);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        var service = Add(v, "enhanced", ("bin/launcher.exe","test"), ("config.yaml","launcher: {}\n"),
            ("server_data/static.sqlite3","fixture"), ("certs/server.crt",cert.ExportCertificatePem()));
        var package = Combine(temp,"gear");
        Disk.Write(Combine(package,"mod.json"), new {
            id="lab.gear", name="装配测试", version="1", apiVersion=Vault.OfcmVersion,
            client=new { enabled=true, contentFiles=new[]{"gear.json"}, capabilities=new[]{"content.items"} },
            server=new { enabled=true, contentFiles=new[]{"gear.json"}, runtime="none" }
        });
        Put(package,"gear.json","{}");
        var gear = v.ImportMod(package,new());
        var setup = stock with { ServerId=service.Id, Mods=[new(gear.Id)] };
        var w = v.Create("装备测试",0,setup,new());
        var root = v.WorldPath(w.Id);
        const string relative = "client/Mods/OFCM/.ofcm/content/item-bindings.json";
        const string list = """
            {"schema":1,"nextCandidate":142,"items":[{"contentId":"lab.gear.reel","systemId":"lab_reel","numericId":141}]}
            """;
        Put(root,relative,list);
        Put(root,relative+".lock","");
        v.CheckWorld(w.Id,new(),false);
        var unexpected = Combine(root,GetDirectoryName(relative)!,"unexpected.dll");
        File.WriteAllText(unexpected,"stub");
        Fails(()=>v.CheckWorld(w.Id,new(),false),"only the allocator files are allowed under .ofcm");
        File.Delete(unexpected);
        Put(root,relative,list.Replace("141","0"));
        Fails(()=>v.CheckWorld(w.Id,new(),false),"reject corrupted bindings");
        Put(root,relative,list);
        var debug = setup with { LogLevel="debug" };
        v.Change(w.Id,debug,new());
        Expect(File.ReadAllText(Combine(root,relative))==list,"settings preserve item numbers");
        v.Repair(w.Id,new());
        Expect(File.ReadAllText(Combine(root,relative))==list,"repair preserves item numbers");

        var path = Configuration.Db(root);
        File.WriteAllBytes(path,[]);
        using (var db = new SaveDatabase(path))
        {
            db.Run("CREATE TABLE item(guid TEXT, item_id TEXT)");
            db.Run("CREATE TABLE rig_component(guid TEXT)");
            db.Run("CREATE TABLE ofcm_item_origin(guid TEXT, item_id TEXT)");
            db.Run("INSERT INTO ofcm_item_origin VALUES ('g','lab_reel')");
            db.Run("INSERT INTO item VALUES ('g','lab_reel')");
            db.Run("INSERT INTO rig_component VALUES ('g')");
        }

        var pure = stock with { FrameworkId="" };
        var hash = Disk.Sha(path);
        var preview = v.PreviewInstall(pure,w.Id,null,new()).GetAwaiter().GetResult();
        Expect(preview.Blocks.Any(s=>s.Contains("装备仍在")),"preview warns of equipped content");
        Fails(()=>v.Change(w.Id,pure,new()),"cannot remove a live item provider");
        Expect(Disk.Sha(path)==hash && v.State.Backups.Count==0,"rejection preserves the live save and creates no backup");
        var save = v.Backup(w.Id,new());
        var copy = v.Create("装备还原",0,save.Setup,new(),restore:save.Id);
        Expect(File.ReadAllText(Combine(v.WorldPath(copy.Id),relative))==list,"restore matches the saved bindings");
        using (var db = new SaveDatabase(path)) db.Run("DELETE FROM item");
        Fails(()=>v.Change(w.Id,pure,new()),"an unresolved mount is still a reference");
        using (var db = new SaveDatabase(path)) db.Run("DELETE FROM rig_component");
        v.Change(w.Id,pure,new());
        v.CheckWorld(w.Id,new(),false);
        v.Change(w.Id,debug,new());
        Expect(File.ReadAllText(Combine(root,relative))==list,"historical origin alone permits a round trip through pure mode");
    }
}
