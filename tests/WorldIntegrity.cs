using Rf4Hub;
using static Rf4Hub.Guard;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private void CheckIntegrityBoundary()
    {
        using var v = new Vault(Combine(temp, "integrity-library"));
        var work = new Work(internet: false);
        var setup = Prepare(v);
        var mod = Mod(v, "integrity.sample");
        var framework = Add(v, "framework", ("winhttp.dll", "loader"), ("dotnet/runtime.dll", "runtime"),
            ("BepInEx/plugins/sample.dll", "plugin"));
        setup = setup with { FrameworkId = framework.Id, Mods = [new(mod.Id, Settings: new() { ["zoom"] = "2" })] };
        var world = v.Create("Integrity", 0, setup, work) with { Problem = "pending", LastCheck = "previous" };
        v.State.Worlds[0] = world;
        v.Commit();
        var root = v.WorldPath(world.Id);
        var library = Combine(v.Root, "library.json");
        var prior = Disk.Sha(library);
        void Quick() => v.CheckWorld(world.Id, work, false);
        void Deep() => v.CheckWorld(world.Id, work, true);

        Quick();
        Expect(Disk.Sha(library) == prior && v.State.World(world.Id) == world,
            "quick integrity checks accept configured MOD settings without committing a check");
        var exe = Configuration.GameExe(root);
        var stamp = File.GetLastWriteTimeUtc(exe);
        var original = File.ReadAllBytes(exe);
        File.WriteAllBytes(exe, new byte[original.Length]);
        File.SetLastWriteTimeUtc(exe, stamp);
        Quick();
        Fails(Deep, "deep verification hashes game files even when length and timestamp match");
        File.SetLastWriteTimeUtc(exe, stamp.AddMinutes(1));
        Fails(Quick, "quick verification rehashes game files when the write timestamp changes");
        File.WriteAllBytes(exe, original);
        File.SetLastWriteTimeUtc(exe, stamp.AddMinutes(1));
        Quick();

        void Tamper(string relative, bool quick)
        {
            var path = Disk.Child(root, relative);
            var bytes = File.ReadAllBytes(path);
            File.WriteAllBytes(path, new byte[bytes.Length]);
            if (quick) Fails(Quick, "quick integrity rejects modified " + relative);
            else
            {
                Quick();
                Fails(Deep, "deep integrity includes " + relative);
            }
            File.WriteAllBytes(path, bytes);
        }
        Tamper("server/bin/launcher.exe", true);
        Tamper("client/winhttp.dll", true);
        Tamper("client/BepInEx/plugins/sample.dll", true);
        Tamper("server/server_data/static.sqlite3", false);
        Tamper("client/dotnet/runtime.dll", false);
        Tamper("client/Mods/OFCM/integrity.sample/ui.txt", false);
        var manifest = Combine(root, "client/Mods/OFCM/integrity.sample/mod.json");
        var content = File.ReadAllText(manifest);
        File.WriteAllText(manifest, "{}");
        Fails(Quick, "quick integrity checks the deployed manifest against applied settings");
        File.WriteAllText(manifest, content);
        var extra = Put(root, "client/BepInEx/patchers/extra.PS1", "unmanaged");
        Fails(Quick, "integrity rejects additional programs under the loader");
        File.Delete(Disk.Child(root, extra.Path));
        var index = Combine(v.Location("packages", setup.ServerId), "index.json");
        var files = v.Index("packages", setup.ServerId);
        Disk.Write(index, files.Skip(1).ToArray());
        Fails(Quick, "quick layout rejects a modified service index before trusting its file list");
        Disk.Write(index, files);
        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            try
            {
                v.CheckWorld(world.Id, new(token: cancel.Token), true);
                throw new Exception("cancelled deep check completed");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        }
        Expect(Disk.Sha(library) == prior && v.State.World(world.Id) == world,
            "failed and cancelled checks preserve the last check, problem and events");

        var old = v.State;
        v.Reload();
        old.Packages.Clear();
        old.Bases.Clear();
        var stamps = Combine(root, "client-files.json");
        Disk.Write(stamps, Array.Empty<LocalStamp>());
        Fails(Quick, "quick integrity requires a complete local stamp list");
        Deep();
        var saved = Disk.Read<Library>(library);
        Expect(saved.World(world.Id) is { Problem: null, LastCheck: not null and not "previous" } &&
            saved.Events.Count(e => e.Task == "环境完整性检查" && e.WorldId == world.Id) == 1,
            "deep verification after reload uses current indexes and commits exactly one successful check");
    }

    private void CheckRepairBoundary()
    {
        using var v = new Vault(Combine(temp, "repair-library"));
        var work = new Work(internet: false);
        var setup = Prepare(v) with { FrameworkId = "" };
        var world = v.Create("Repair", 0, setup, work) with { LastCheck = "old", Problem = "damaged" };
        var root = v.WorldPath(world.Id);
        var b = v.State.Base(setup.BaseId);
        v.State.Worlds[0] = world;
        v.State.Bases[0] = b with { Healthy = false };
        v.State.Bases.Add(b with { Id = NewId(), Version = "other" });
        v.State.Bases.Add(b with { Id = NewId(), Build = "other" });
        v.Commit();
        var data = Put(root, "server/data/rf4server.db", "SQLite format 3\0save");
        var wal = Put(root, "server/data/rf4server.db-wal", "wal");
        var log = Put(root, "server/logs/session.log", "log");
        var gateway = Put(root, "server/ofcm-mods/.ofcm-quarantine/record", "owned");
        var unmanaged = Put(root, "client/unknown.dll", "old");
        var yaml = Combine(root, "server/config.yaml");
        File.Delete(yaml);
        bool Preserved() => new[] { data, wal, log, gateway }.All(f => Disk.Sha(Disk.Child(root, f.Path)) == f.Sha256);
        bool NoStage() => !Directory.EnumerateFileSystemEntries(Combine(v.Root, "staging")).Any();
        World Repair() => v.Repair(world.Id, work);
        Fails(() => Repair(), "repair rejects replacements matching only the version or only the build");
        Expect(v.State.Backups.Count == 0 && NoStage() && Preserved(), "unavailable repair source fails before backup or swap");

        var candidate = b with { Id = NewId() };
        v.State.Bases.Add(candidate);
        void BaseFile(string name)
        {
            var file = Put(v.BasePath(candidate.Id), name, "stub only - never executed");
            Disk.Write(Combine(v.Location("bases", candidate.Id), "index.json"), new[] { file });
        }
        BaseFile("wrong.exe");
        v.Commit();
        var state = v.State;
        Fails(() => Repair(), "repair performs a strict quick check inside the swap");
        Expect(!ReferenceEquals(state, v.State) && v.State.World(world.Id).Setup.BaseId == b.Id &&
            v.State.World(world.Id).Problem == "damaged" && !File.Exists(yaml) && File.Exists(Disk.Child(root, unmanaged.Path)) &&
            v.State.Snapshots.Count == 0 && v.State.Backups.Single().Setup.BaseId == b.Id && Preserved() && NoStage(),
            "failed repair reloads and rolls back files but retains the standard save backup despite missing YAML");
        BaseFile("rf4_x64.exe");
        using (var cancel = new CancellationTokenSource())
        {
            try
            {
                v.Repair(world.Id, new(p => { if (p.Item == "rf4_x64.exe") cancel.Cancel(); }, cancel.Token));
                throw new Exception("cancelled repair committed");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        }
        Expect(v.State.Backups.Count == 2 && v.State.Snapshots.Count == 0 && NoStage() && !File.Exists(yaml) && Preserved(),
            "repair cancellation after backup leaves the live tree and recovery journal untouched");
        var repaired = Repair();
        var snap = v.State.Snapshots.Single();
        Expect(repaired.Setup.BaseId == candidate.Id && repaired.LastCheck == null && repaired.Problem == null &&
            snap.Setup.BaseId == b.Id && v.State.Backups.Count == 3 && v.State.SelectedWorldId == world.Id &&
            v.State.Events.Count(e => e.Task == "修复受管文件") == 1 && v.State.Events.All(e => e.Task != "环境完整性检查"),
            "repair selects a healthy matching base and commits its snapshot without a separate deep check");
        Expect(Preserved() && NoStage() && File.Exists(yaml) && !File.Exists(Disk.Child(root, unmanaged.Path)) &&
            Disk.Sha(Combine(v.Root, "recovery", snap.Id, unmanaged.Path)) == unmanaged.Sha256,
            "repair keeps DB, WAL, logs and quarantine live and moves unknown client files to recovery");
        v.Reload();
        v.CheckWorld(world.Id, work, true);
        v.CheckBackup(v.State.Backups.Last().Id, work);
    }

    private void CheckIntegrityComponents()
    {
        var dir = Combine(temp, "integrity-components");
        var work = new Work(internet: false);
        var baseFile = Put(dir, "rf4_x64.exe", "stub");
        var client = new ClientBase("base", "1", "build", "local", dir, "", "", baseFile.Bytes, 0, 1);
        var setup = new Setup(client.Id, "service", "loader", "CN", "info", []);
        var world = new World(NewId(), "Component", 1, setup, Now(), LastCheck: "previous", Problem: "repair");
        var root = Combine(dir, "worlds", world.Id);
        string Source(string id) => Combine(dir, id);
        var indexes = new Dictionary<string, FileRecord[]>
        {
            ["service"] = [Put(Source("service"), "config.yaml", "launcher: {}\n"),
                Put(Source("service"), "bin/launcher.exe", "service"), Put(Source("service"), "bin/join.exe", "legacy")],
            ["loader"] = [Put(Source("loader"), "winhttp.dll", "loader")]
        };
        var catalog = indexes.ToDictionary(pair => pair.Key, pair => new Package(pair.Key,
            pair.Key == "service" ? "server" : "framework", "1", pair.Key, Disk.Digest(pair.Value),
            pair.Value.Sum(f => f.Bytes), "", "1"));
        Package Get(string id) => catalog[id];
        string Resolve(string id, FileRecord file) => Disk.Child(dir, file.Path);
        static void NoAssets(ClientBase b, FileRecord file, string path) => throw new Exception("unexpected shared asset");
        var game = new BaseDeployment(client, 3, [baseFile], Resolve, NoAssets);
        var deployment = new WorldDeployment(new DeploymentPackages(Get, id => indexes[id], Source));
        deployment.StageNew(root, root, setup, game, work, data => Put(data, "rf4server.db", "live"));
        var lookups = new List<string>();
        var packages = new PackageFiles(Get, id => { lookups.Add(id); return indexes[id]; }, Source);
        var check = new WorldIntegrity(packages, new WorldAssets(client, 3, false, Resolve, NoAssets),
            id => id == client.Id ? [baseFile] : throw new Exception("unexpected base"), ["winhttp.dll"]);
        var yaml = Combine(root, "server/config.yaml");
        var stamps = Combine(root, "client-files.json");
        var hash = Disk.Sha(stamps);
        check.Check(world, root, work, true);
        Expect(lookups.SequenceEqual(["service", "loader"]) && Disk.Sha(stamps) == hash && world.LastCheck == "previous",
            "standalone deep check reuses verified inventories without updating world metadata or stamps");
        var login = Combine(root, "server/bin/join.exe");
        File.WriteAllText(login, "edited");
        Fails(() => check.Check(world, root, work, false), "quick inspection verifies legacy login bytes only when present");
        File.Delete(login);
        var old = Configuration.GameExe(Combine(dir, "moved", "worlds", world.Id));
        Configuration.Server(yaml, yaml, old, setup, false);
        Fails(() => check.Check(world, root, work, false), "ordinary inspection requires the live client path");
        check.Check(world, root, work, false, allowRelocation: true);
        Expect(Configuration.Get(Configuration.Load(yaml), "launcher", "game_path") == old,
            "pre-switch relocation accepts the same world without rewriting YAML");
        File.WriteAllText(yaml, File.ReadAllText(yaml).Replace("data/rf4server.db", "data/other.db"));
        Fails(() => check.Check(world, root, work, false, allowRelocation: true),
            "relocation cannot waive the standard database path");

        const string bindings = "client/Mods/OFCM/.ofcm/content/item-bindings.json";
        var allocation = Put(root, bindings, """{"schema":1,"nextCandidate":1,"items":[]}""");
        Put(root, "server/ofcm-mods/.ofcm-quarantine/data", "private");
        Put(root, "server/ofcm-mods/removed/mod.json", "{}");
        Put(root, "server/ofcm-mods/.ofcm-disabled", "removed");
        var original = Disk.Sha(yaml);
        var stage = Combine(dir, "repair");
        var replacement = client with { Id = "replacement" };
        var selected = new WorldRepair(world, client with { Healthy = false },
            [replacement, replacement with { Id = "later" }], proposed => new(proposed, [], [], [], [], 0, 123, false));
        var (changed, paths) = selected.Stage(stage, root, deployment, (chosen, bytes) =>
        {
            Expect(chosen == replacement && bytes == 123, "repair chooses the first healthy matching build and uses the checked estimate");
            return new(chosen, 3, [baseFile], Resolve, NoAssets);
        }, work);
        Expect(paths.SequenceEqual(["client", "client-files.json", "server/bin", "server/config.yaml",
                "server/certs", "server/server_data", "server/ofcm-mods/removed", "server/ofcm-mods/.ofcm-disabled"]) &&
            Disk.Sha(yaml) == original && File.ReadAllText(Configuration.Db(root)) == "live" && !File.Exists(Combine(stage, "operation.json")),
            "repair prepares only managed swap entries and leaves live data, quarantine and journaling to the owner");
        var next = Combine(stage, "new");
        Expect(changed is { LastCheck: null, Problem: null, Shared: 0 } && changed.Setup.BaseId == replacement.Id &&
            changed.Private == Disk.Files(next).Sum(path => new FileInfo(path).Length) &&
            Disk.Sha(Disk.Child(next, bindings)) == allocation.Sha256 && !File.Exists(Configuration.Db(next)),
            "repair measures the rebuilt tree including bindings without copying the live database");
    }

    private void CheckRepairRecovery()
    {
        var library = Combine(temp, "repair-recovery");
        var work = new Work(internet: false);
        string stage, root, id, before;
        using (var v = new Vault(library))
        {
            var setup = Prepare(v) with { FrameworkId = "" };
            var w = v.Create("Interrupted repair", 0, setup, work);
            id = w.Id;
            root = v.WorldPath(id);
            Put(root, "server/data/rf4server.db", "preserved");
            before = Disk.Sha(Configuration.GameExe(root));
            stage = v.Location("staging", NewId());
            var repair = new WorldRepair(w, v.State.Base(setup.BaseId), v.State.Bases, s => v.CheckPlan(s));
            var packages = new DeploymentPackages(v.State.Package, key => v.Index("packages", key), v.PackagePath);
            var (_, paths) = repair.Stage(stage, root, new WorldDeployment(packages), (b, _) =>
                new(b, v.State.Schema, v.Index("bases", b.Id), v.ReadBaseFile, (_, _, _) => throw new Exception()), work);
            Disk.Write(Combine(stage, "operation.json"), new
            {
                worldId = id, commitId = NewId(), entries = paths, keepOld = true,
                added = paths.Where(path => !Path.Exists(Disk.Child(root, path))).ToArray()
            });
            // Stop between the completed client tree swap and the stamp file replacement.
            Directory.CreateDirectory(Combine(stage, "old"));
            Directory.Move(Combine(root, "client"), Combine(stage, "old/client"));
            Directory.Move(Combine(stage, "new/client"), Combine(root, "client"));
            File.WriteAllText(Configuration.GameExe(root), "interrupted");
            File.Move(Combine(root, "client-files.json"), Combine(stage, "old/client-files.json"));
        }
        using var reopened = new Vault(library, existingOnly: true);
        reopened.CheckWorld(id, work, false);
        Expect(Disk.Sha(Configuration.GameExe(root)) == before && File.ReadAllText(Configuration.Db(root)) == "preserved" &&
            reopened.State.Snapshots.Count == 0 && !Directory.Exists(stage) &&
            !Directory.EnumerateFileSystemEntries(Combine(library, "recovery")).Any(),
            "restart restores the old client tree and stamps after an interrupted uncommitted repair");
    }
}
