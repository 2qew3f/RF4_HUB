using System.Text.Json;
using Rf4Hub;
using static Rf4Hub.Guard;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private void CheckWorldDeployment()
    {
        using var v = new Vault(Combine(temp, "deployment-library"));
        var work = new Work(internet: false);
        var client = Prepare(v);
        var plain = client with { FrameworkId = "" };
        var library = Combine(v.Root, "library.json");
        bool Clean() => !Directory.EnumerateFileSystemEntries(Combine(v.Root, "staging")).Any();
        var original = Disk.Sha(library);
        var b = v.State.Base(plain.BaseId);
        v.CheckPlan(plain);
        v.State.Bases[0] = b with { Healthy = false };
        Fails(() => v.Create("blocked", 0, plain, work), "create rechecks base health after planning");
        v.Reload();
        Fails(() => v.Create("ambiguous", 0, plain, work, cloneSave: "a", restore: "b"),
            "create requires a single progress source");
        using (var cancel = new CancellationTokenSource())
        {
            try
            {
                v.Create("cancelled", 0, plain, new(_ => cancel.Cancel(), cancel.Token));
                throw new Exception("cancelled deployment published");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        }
        Expect(Clean() && v.State.Worlds.Count == 0 && !Directory.EnumerateDirectories(Combine(v.Root, "worlds")).Any()
            && Disk.Sha(library) == original, "failed and cancelled creates leave no staged or published world");

        var w = v.Create("  Original  ", 20, plain, work);
        var root = v.WorldPath(w.Id);
        var yaml = Combine(root, "server", "config.yaml");
        var stamps = Combine(root, "client-files.json");
        Expect(w.Name == "Original" && w.Cover == 6 && v.State.SelectedWorldId == w.Id &&
            Configuration.Get(Configuration.Load(yaml), "launcher", "game_path") == Configuration.GameExe(root) &&
            w.Private == Disk.Files(root).Sum(f => new FileInfo(f).Length) && w.Shared == 0,
            "create records the final client path, selection and private size");
        Put(root, "server/data/rf4server.db", "SQLite format 3\0progress");
        Put(root, "server/data/rf4server.db-wal", "wal");
        Put(root, "server/data/.backups/old.db", "exclude");
        Put(root, "hub-state/item-bindings.json", """{"schema":1,"nextCandidate":2,"items":[]}""");
        var copy = v.Create("Copy", 0, client, work, cloneSave: w.Id);
        var copyRoot = v.WorldPath(copy.Id);
        var db = Configuration.Db(root);
        var digest = Disk.Sha(db);
        File.AppendAllText(Configuration.Db(copyRoot), "private");
        Expect(Disk.Sha(db) == digest && File.ReadAllText(Configuration.Db(copyRoot) + "-wal") == "wal" &&
            !Directory.Exists(Combine(copyRoot, "server/data/.backups")) &&
            File.Exists(Combine(copyRoot, "client/Mods/OFCM/.ofcm/content/item-bindings.json")) &&
            !File.Exists(Combine(copyRoot, "server/data/hub-ofcm-bindings.json")),
            "clone isolates progress, keeps WAL and places saved bindings under the new loader");

        var next = Add(v, "server", ("bin/launcher.exe", "replacement"), ("bin/join.exe", "excluded"),
            ("bin/join.json", "foreign"), ("certs/server.key", "foreign"), ("server_data/static.sqlite3", "foreign"),
            ("rf4ss-build.json", "receipt"), ("data/rf4server.db", "foreign"));
        var proposed = client with { ServerId = next.Id };
        Put(root, "server/bin/join.json", "local");
        Put(root, "server/certs/server.key", "local");
        Put(root, "server/rf4ss-core.json", "old receipt");
        var yamlHash = Disk.Sha(yaml);
        var stampHash = Disk.Sha(stamps);
        v.Enqueue(w.Id, proposed);
        var old = v.State;
        v.Reload();
        old.Packages.Clear();
        Fails(() => v.Change(w.Id, plain, work), "ordinary change still rejects an empty diff");
        v.State.Bases[0] = b with { Healthy = false };
        Fails(() => v.Change(w.Id, proposed, work), "change rechecks queued plans before backup");
        v.Reload();
        Expect(v.State.Backups.Count == 0 && v.State.Pending.Count == 1, "blocked plan leaves save and queue untouched");
        var launcher = Combine(v.PackagePath(next.Id), "bin/launcher.exe");
        File.WriteAllText(launcher, "corrupt");
        Fails(() => v.Change(w.Id, proposed, work), "change rejects a corrupted package during staging");
        Expect(Clean() && v.State.Backups.Count == 1 && v.State.Pending.Count == 1 && v.State.Snapshots.Count == 0 &&
            Disk.Sha(yaml) == yamlHash && !File.Exists(Combine(root, "client/winhttp.dll")) && Disk.Sha(db) == digest,
            "failed staging retains the committed backup and pending change without swapping files");
        File.WriteAllText(launcher, "replacement");
        var changed = v.Change(w.Id, proposed, work, "test switch");
        Expect(v.State.Snapshots.Single() is { Reason: "test switch" } snap && snap.Setup.ServerId == plain.ServerId &&
            v.State.Pending.Count == 0 && v.State.Backups.Count == 2 && changed.Setup == proposed &&
            File.ReadAllText(Combine(root, "server/bin/launcher.exe")) == "replacement" &&
            File.ReadAllText(Combine(root, "server/rf4ss-build.json")) == "receipt" &&
            !File.Exists(Combine(root, "server/rf4ss-core.json")), "successful change swaps binaries and provenance with one snapshot");
        Expect(!File.Exists(Combine(root, "server/bin/join.exe")) &&
            File.ReadAllText(Combine(root, "server/bin/join.json")) == "local" &&
            File.ReadAllText(Combine(root, "server/certs/server.key")) == "local" &&
            File.ReadAllText(Combine(root, "server/server_data/static.sqlite3")) == "fixture" &&
            Disk.Sha(db) == digest && Disk.Sha(stamps) == stampHash && Clean(),
            "change preserves local identity, static resources, base stamps and progress");
        File.AppendAllText(db, "played");
        Fails(() => v.Undo(v.State.Snapshots.Single().Id, work), "undo checks the save stamp after a risky change");

        if (!OperatingSystem.IsWindows()) return;
        // Deny replacement of the state file, while allowing Swap to reload it on failure.
        var stateHash = Disk.Sha(library);
        var currentYaml = Disk.Sha(yaml);
        using var held = File.OpenRead(library);
        try
        {
            v.Create("failed commit", 0, plain, work);
            throw new Exception("expected create commit to fail");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        Expect(v.State.SelectedWorldId == copy.Id && v.State.Worlds.Count == 2 &&
            Directory.GetDirectories(Combine(v.Root, "worlds")).Length == 2 && Clean() && Disk.Sha(library) == stateHash,
            "failed create commit restores selection and removes the renamed tree");
        var state = v.State;
        try
        {
            v.Change(w.Id, proposed with { LogLevel = "debug" }, work);
            throw new Exception("expected change commit to fail");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        Expect(!ReferenceEquals(v.State, state) && v.State.Snapshots.Count == 1 && v.State.World(w.Id).Setup.LogLevel == "info" &&
            Disk.Sha(yaml) == currentYaml && Disk.Sha(library) == stateHash && Clean(),
            "failed change commit reloads the library and rolls back the staged configuration");
    }

    private void CheckDeploymentAssets()
    {
        if (!OperatingSystem.IsWindows() || new DriveInfo(GetPathRoot(temp)!).DriveFormat != "NTFS") return;
        using var v = new Vault(Combine(temp, "deployment-assets"));
        var setup = Prepare(v) with { FrameworkId = "" };
        var work = new Work(internet: false);
        var b = v.State.Base(setup.BaseId);
        var files = v.Index("bases", b.Id);
        const string rel = "rf4_x64_Data/scene.resource";
        var external = Combine(temp, "deployment-external");
        var source = Disk.Child(external, rel);
        Directory.CreateDirectory(GetDirectoryName(source)!);
        var bytes = new byte[1 << 20];
        File.WriteAllBytes(source, bytes);
        var entry = new SteamDepot.Entry(rel, bytes.Length, Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(bytes)));
        v.State.Schema = 1;
        var asset = v.MaterializeAsset(source, Disk.Child(v.BasePath(b.Id), rel), entry, [], work, 0, bytes.Length);
        files.Add(asset);
        Disk.Write(Combine(v.Location("bases", b.Id), "index.json"), files);
        v.State.Bases[0] = b with { Count = files.Count, Bytes = b.Bytes + asset.Bytes, SharedBytes = asset.Bytes };
        var first = v.Create("Legacy", 0, setup, work);
        var firstRoot = v.WorldPath(first.Id);
        Expect(first.Shared == asset.Bytes && first.Private + first.Shared == Disk.Files(firstRoot).Sum(p => new FileInfo(p).Length) &&
            SharedAssets.Protected(Combine(firstRoot, "client", rel)), "legacy deployment counts a protected hard link only once");
        v.CheckWorld(first.Id, work, false);
        v.CheckWorld(first.Id, work, true);
        v.CompactAssets();
        v.ActivateAssets(first, work);
        var second = v.Create("Pooled", 0, setup, work);
        var root = v.WorldPath(second.Id);
        Expect(second.Shared == asset.Bytes && second.Private == Disk.Files(root).Sum(p => new FileInfo(p).Length) &&
            Disk.Read<JsonElement>(Combine(root, "client-files.json")).GetArrayLength() == 2 &&
            !File.Exists(Combine(root, "client", rel)) && v.State.ResourceWorld == first.Id &&
            Disk.Sha(Combine(firstRoot, "client", rel)) == asset.Sha256,
            "pooled deployment records shared bytes without moving a borrowed asset");
        v.CheckWorld(second.Id, work, true);
        var repaired = v.Repair(second.Id, work);
        Expect(repaired.Shared == asset.Bytes && v.State.ResourceWorld == first.Id &&
            !File.Exists(Combine(root, "client", rel)) && Disk.Sha(Combine(firstRoot, "client", rel)) == asset.Sha256,
            "deep check and repair of an idle world leave another world's pooled checkout in place");
        v.Repair(first.Id, work);
        Expect(v.State.ResourceWorld == null && !File.Exists(Combine(firstRoot, "client", rel)) &&
            Disk.Sha(v.ReadBaseFile(b.Id, asset)) == asset.Sha256, "repair returns its own checkout before rebuilding");
        var conflict = Combine(root, "client", rel);
        Directory.CreateDirectory(GetDirectoryName(conflict)!);
        File.WriteAllText(conflict, "collision");
        Fails(() => v.CheckWorld(second.Id, work, false), "quick check refuses an independent copy on a shared path");
        File.Delete(conflict);
        v.CheckWorld(second.Id, work, true);

        v.State.Schema = 3;
        var linked = NewId();
        var game = Put(v.BasePath(linked), "rf4_x64.exe", "linked game");
        var reference = v.ReferenceAsset(source, entry, work, 0, bytes.Length);
        Disk.Write(Combine(v.Location("bases", linked), "index.json"), new[] { game, reference });
        v.State.Bases.Add(b with { Id = linked, Source = external, Channel = Standalone.Channel, Proof = "package",
            Count = 2, Bytes = game.Bytes + reference.Bytes, SharedBytes = reference.Bytes, Linked = true });
        var selected = setup with { BaseId = linked };
        var idle = v.Create("Linked", 0, selected, work);
        Expect(idle.Shared == reference.Bytes && !File.Exists(Combine(v.WorldPath(idle.Id), "client", rel)) &&
            !v.HoldingLinks && Disk.Sha(source) == reference.Sha256, "idle deployment verifies external assets without attaching them");
        v.ActivateAssets(idle, work);
        v.CheckWorld(idle.Id, work, false);
        v.CheckWorld(idle.Id, work, true);
        Expect(v.HoldingLinks && v.State.ResourceWorld == idle.Id, "checking a live external alias retains the source lock");
        v.Repair(idle.Id, work);
        Expect(!v.HoldingLinks && v.State.ResourceWorld == null && !File.Exists(Combine(v.WorldPath(idle.Id), "client", rel)) &&
            Disk.Sha(source) == reference.Sha256, "linked repair detaches the alias and leaves the external source untouched");
        bytes[0] = 1;
        File.WriteAllBytes(source, bytes);
        File.SetLastWriteTimeUtc(source, new DateTime(reference.VerifiedWrite, DateTimeKind.Utc).AddMinutes(1));
        Fails(() => v.CheckWorld(idle.Id, work, false), "quick integrity rechecks a modified external source");
        Fails(() => v.Create("Stale link", 0, selected, work), "linked deployment rejects a changed same-size external asset");
    }

    // Exercise the staging boundary with files and lookups only, without opening a Vault.
    private void CheckStagedWorld()
    {
        var root = Combine(temp, "isolated-deployment");
        var source = Combine(root, "base");
        var exe = Put(source, "rf4_x64.exe", "game");
        var resource = Put(source, "sample.resource", "unprotected") with { Shared = true };
        var client = new ClientBase("game", Vault.GameVersion, "build", "local", source, "", "",
            exe.Bytes + resource.Bytes, resource.Bytes, 2);
        var game = new BaseDeployment(client, 1, [exe, resource], (_, file) => Disk.Child(source, file.Path),
            (_, _, _) => throw new Exception("legacy deployment checked the resource pool"));
        var work = new Work(internet: false);
        var records = new Dictionary<string, List<FileRecord>>();
        var packages = new Dictionary<string, Package>();
        string Folder(string id) => Combine(root, "packages", id);
        void AddPackage(string id, string kind, params (string Path, string Text)[] items)
        {
            var files = records[id] = items.Select(item => Put(Folder(id), item.Path, item.Text)).ToList();
            packages[id] = new(id, kind, "1", id, Disk.Digest(files), files.Sum(x => x.Bytes), "", Vault.GameVersion);
        }
        AddPackage("stock", "server", ("bin/launcher.exe", "old"), ("config.yaml", "launcher: {}\n"),
            ("bin/join.exe", "skip"), ("rf4ss-core.json", "outgoing"));
        AddPackage("overlay", "enhanced", ("bin/launcher.exe", "new"), ("bin/join.exe", "skip"),
            ("bin/join.json", "skip"), ("data/rf4server.db", "skip"), ("certs/server.key", "skip"),
            ("ofcm-install.json", "incoming"));
        AddPackage("loader", "framework", ("winhttp.dll", "runtime"));
        AddPackage("mod", "mod", ("mod.json", """{"id":"test.owned","version":"1","client":{},"settings":{"key":"old"}}"""));
        packages["mod"] = packages["mod"] with { Mod = ModManifest.Read(Folder("mod"), records["mod"]) };
        var overlayReads = 0;
        var lookup = new DeploymentPackages(id => packages[id], id =>
        {
            if (id == "overlay") overlayReads++;
            return records[id];
        }, Folder);
        var deployment = new WorldDeployment(lookup);
        var world = Combine(root, "world");
        var stage = Combine(root, "full");
        var plain = new Setup("game", "stock", "", "CN", "info", []);
        var size = deployment.StageNew(stage, world, plain, game, work, data =>
        {
            Expect(Directory.Exists(data) && File.Exists(Combine(stage, "server/config.yaml")),
                "progress is staged after service configuration");
            Put(data, "rf4server.db", "progress");
        });
        var copied = Combine(stage, "client", resource.Path);
        Expect(size.Shared == 0 && size.Private == Disk.Files(stage).Sum(f => new FileInfo(f).Length) &&
            Disk.Sha(copied) == resource.Sha256 && !File.Exists(Combine(stage, "server/bin/join.exe")) &&
            !Directory.Exists(world), "unprotected legacy assets fall back to private copies and staging never publishes");
        File.AppendAllText(copied, "edited");
        Expect(Disk.Sha(Combine(source, resource.Path)) == resource.Sha256, "fallback copy is independent of its base");
        Directory.Move(stage, world);
        WorldChange Change(Setup before, Setup after, bool review = false) =>
            new(lookup, before, new(after, [], [], [], [], 0, 0, before.ServerId != after.ServerId), review);
        var enhanced = plain with { ServerId = "overlay" };
        var change = Change(plain, enhanced);
        var swap = Combine(root, "switch");
        var paths = change.Stage(swap, world, work);
        Expect(overlayReads == 1 && change.CheckGateway && change.CheckBefore && change.CheckAfter && change.ProtectSave &&
            paths.SequenceEqual(["server/config.yaml", "server/rf4ss-core.json", "server/ofcm-install.json",
                "server/bin/launcher.exe", "server/ofcm-mods"]),
            "server switch selects only managed receipts, executables, configuration and MOD paths");
        Expect(File.ReadAllText(Combine(world, "server/bin/launcher.exe")) == "old" &&
            File.ReadAllText(Combine(swap, "new/server/bin/launcher.exe")) == "new" &&
            !File.Exists(Combine(swap, "new/server/rf4ss-core.json")) && !File.Exists(Combine(swap, "operation.json")),
            "staging leaves outgoing files and journal ownership to the caller");
        Put(world, "server/ofcm-mods/.ofcm-quarantine/data", "keep");
        Put(world, "server/ofcm-mods/.ofcm-disabled", "retired");
        Put(world, "server/ofcm-mods/retired/mod.json", "{}");
        var sync = Change(enhanced, enhanced, true);
        Expect(!sync.CheckGateway && !sync.CheckBefore && sync.CheckAfter && sync.ProtectSave &&
            sync.Stage(Combine(root, "sync"), world, work).SequenceEqual(
                ["server/config.yaml", "server/ofcm-mods/retired", "server/ofcm-mods/.ofcm-disabled"]),
            "reconciliation protects progress and excludes gateway-owned data even without a setup diff");

        var loaded = plain with { FrameworkId = "loader", Mods = [new("mod", Settings: new() { ["key"] = "new" })] };
        var install = Combine(root, "loader");
        var loaderPaths = Change(plain, loaded).Stage(install, world, work);
        var manifest = Combine(install, "new/client/Mods/OFCM/test.owned/mod.json");
        Expect(loaderPaths.Contains("hub-state/item-bindings.json") && !loaderPaths.Contains("client") &&
            Disk.Read<JsonElement>(manifest).GetProperty("settings").GetProperty("key").GetString() == "new" &&
            Disk.Sha(Combine(Folder("mod"), "mod.json")) == records["mod"][0].Sha256,
            "loader change stages settings on a private manifest and preserves the original package");
        records["mod"].Add(Put(Folder("mod"), "mod.sig", "signed"));
        packages["mod"] = packages["mod"] with { Digest = Disk.Digest(records["mod"]) };
        Fails(() => Change(plain, loaded).Stage(Combine(root, "signed"), world, work),
            "a signed MOD cannot be rewritten by deployment");
        Put(world, "client/winhttp.dll", "manual");
        Fails(() => Change(plain, loaded with { Mods = [] }).Stage(Combine(root, "manual"), world, work),
            "loader switch refuses to overwrite an unmanaged client file");
    }

    private void CheckDeploymentRecovery()
    {
        var library = Combine(temp, "deployment-recovery");
        var work = new Work(internet: false);
        string id, stage, root, prior;
        using (var v = new Vault(library))
        {
            var setup = Prepare(v);
            var world = v.Create("Recovery", 0, setup with { FrameworkId = "" }, work);
            id = world.Id;
            root = v.WorldPath(id);
            prior = Disk.Sha(Combine(root, "server/config.yaml"));
            Put(root, "server/data/rf4server.db", "preserve");
            stage = v.Location("staging", NewId());
            var packages = new DeploymentPackages(v.State.Package, key => v.Index("packages", key), v.PackagePath);
            var change = new WorldChange(packages, world.Setup, v.CheckPlan(setup, id), false);
            var entries = change.Stage(stage, root, work);
            Disk.Write(Combine(stage, "operation.json"), new
            {
                worldId = id, commitId = NewId(), entries,
                added = entries.Where(rel => !Path.Exists(Disk.Child(root, rel))).ToArray()
            });
            // Power loss after replacing the config and adding the first loader directory.
            Directory.CreateDirectory(Combine(stage, "old/server"));
            File.Move(Combine(root, "server/config.yaml"), Combine(stage, "old/server/config.yaml"));
            File.Move(Combine(stage, "new/server/config.yaml"), Combine(root, "server/config.yaml"));
            Directory.Move(Combine(stage, "new/client/BepInEx"), Combine(root, "client/BepInEx"));
        }
        string committed;
        using (var reopened = new Vault(library, existingOnly: true))
        {
            Expect(!Directory.Exists(stage) && !Directory.Exists(Combine(root, "client/BepInEx")) &&
                Disk.Sha(Combine(root, "server/config.yaml")) == prior && !reopened.State.World(id).Setup.HasClient &&
                File.ReadAllText(Configuration.Db(root)) == "preserve", "restart reverses a partial loader swap using its added paths");
            var current = reopened.State.World(id);
            reopened.Change(id, current.Setup with { LogLevel = "debug" }, work);
            committed = reopened.State.Snapshots.Single().Id;
            stage = reopened.Location("staging", NewId());
            Put(stage, "old/server/config.yaml", "old");
            Disk.Write(Combine(stage, "operation.json"), new
            {
                worldId = id, commitId = committed, entries = new[] { "server/config.yaml" }, keepOld = true
            });
        }
        using var recovered = new Vault(library, existingOnly: true);
        recovered.CheckWorld(id, work, false);
        Expect(!Directory.Exists(stage) && recovered.State.World(id).Setup.LogLevel == "debug" &&
            File.ReadAllText(Combine(library, "recovery", committed, "server/config.yaml")) == "old" &&
            File.ReadAllText(Configuration.Db(root)) == "preserve", "restart finishes a committed swap and retains its recovery copy");
    }
}
