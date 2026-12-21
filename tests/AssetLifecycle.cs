using Rf4Hub;
using static Rf4Hub.Guard;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private void CheckAssetLifecycle()
    {
        if (!OperatingSystem.IsWindows() || new DriveInfo(GetPathRoot(temp)!).DriveFormat != "NTFS") return;
        CheckPoolOwnership();
        CheckCompactionRecovery();
        CheckExternalRecovery();
        CheckStorageRollback();
        CheckPoolFiles();
        CheckLinkSession();
    }

    private static FileRecord AssetFixture(string source, char name, bool linked = false)
    {
        var file = Put(source, $"rf4_x64_Data/{name}.resource", new string(name, 1 << 20));
        var path = Disk.Child(source, file.Path);
        if (!linked && !SharedAssets.Protect(path)) throw new Exception("cannot protect fixture");
        return file with { Shared = true, VerifiedWrite = File.GetLastWriteTimeUtc(path).Ticks };
    }

    private static World RegisterAssets(Vault v, string id, FileRecord[] files, string? external = null)
    {
        var total = files.Sum(f => f.Bytes);
        Disk.Write(Combine(v.Location("bases", id), "index.json"), files);
        v.State.Bases.Add(new(id, "fixture", "1", Standalone.Channel, external ?? "local", "package",
            Now(), total, total, files.Length, Linked: external != null));
        var world = new World(NewId(), "borrower", 0, new(id, "", "", "CN", "info", []), Now(), Shared: total);
        v.State.Worlds.Add(world);
        v.Commit();
        return world;
    }

    private static void ExpectLockedWrite(Action operation, string title)
    {
        try { operation(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Expect(true, title); return; }
        throw new Exception("Expected a blocked write for " + title);
    }

    private void CheckPoolOwnership()
    {
        var library = Combine(temp, "ownership-library");
        var state = Combine(library, "library.json");
        string? Owner() => Disk.Read<Library>(state).ResourceWorld;
        var id = NewId();
        World w;
        FileRecord a, b;
        string homeA, homeB, first, second;
        using (var v = new Vault(library))
        {
            a = AssetFixture(v.BasePath(id), 'a');
            b = AssetFixture(v.BasePath(id), 'b');
            v.PoolImport(v.BasePath(id), [a, b]);
            w = RegisterAssets(v, id, [a, b]);
            homeA = v.ReadBaseFile(id, a);
            homeB = v.ReadBaseFile(id, b);
            first = Combine(v.WorldPath(w.Id), "client", a.Path);
            second = Combine(v.WorldPath(w.Id), "client", b.Path);
            using (File.OpenRead(state))
                ExpectLockedWrite(() => v.ActivateAssets(w, new()), "checkout fails before moving files when ownership cannot commit");
            Expect(v.State.ResourceWorld == null && Owner() == null && File.Exists(homeA) && File.Exists(homeB),
                "failed ownership reservation restores the in-memory and persisted owner");
            Directory.CreateDirectory(GetDirectoryName(second)!);
            File.WriteAllText(second, "foreign");
            var reserved = false;
            Fails(() => v.ActivateAssets(w, new(_ => reserved = Owner() == w.Id && File.Exists(homeA))),
                "checkout refuses to replace a foreign file partway through the manifest");
            Expect(reserved && Owner() == w.Id && !File.Exists(homeA) && File.Exists(homeB) &&
                Disk.Sha(first) == a.Sha256 && File.ReadAllText(second) == "foreign",
                "the borrower is durable before the first move and remains recorded after partial checkout");
        }
        using var reopened = new Vault(library, existingOnly: true);
        Expect(reopened.ReadBaseFile(id, a) == GetFullPath(first) && reopened.ReadBaseFile(id, b) == homeB,
            "reopening a partial checkout resolves each asset at its actual location");
        File.Move(second, second + ".foreign");
        reopened.ActivateAssets(w, new());
        var stale = reopened.State;
        reopened.Reload();
        stale.Bases.Clear();
        stale.Worlds.Clear();
        stale.ResourceWorld = null;
        Expect(reopened.ReadBaseFile(id, b) == GetFullPath(second) && SharedAssets.Protected(second),
            "checkout retry completes the missing moves and uses current ownership after reload");
        using (File.OpenRead(second))
            ExpectLockedWrite(reopened.ReturnAssets, "return stops when a later asset is locked");
        Expect(Owner() == w.Id && reopened.State.ResourceWorld == w.Id && File.Exists(homeA) && File.Exists(second),
            "partial return keeps the persisted borrower until all assets are home");
        using (File.OpenRead(state))
            ExpectLockedWrite(reopened.ReturnAssets, "a failed final state write leaves the return retryable");
        Expect(Owner() == w.Id && reopened.State.ResourceWorld == w.Id && File.Exists(homeA) && File.Exists(homeB),
            "failed release commit keeps ownership even after the last move");
        reopened.ReturnAssets();
        Expect(Owner() == null && !File.Exists(first) && !File.Exists(second) && Disk.Sha(homeA) == a.Sha256 &&
            Disk.Sha(homeB) == b.Sha256 && SharedAssets.Protected(homeA) && SharedAssets.Protected(homeB),
            "retry clears ownership only after verifying both protected files");
        var other = w with { Id = NewId(), Name = "other" };
        reopened.State.Worlds.Add(other);
        reopened.Commit();
        reopened.ActivateAssets(w, new());
        var handedOff = false;
        reopened.ActivateAssets(other, new(_ => handedOff = Owner() == other.Id && File.Exists(homeA) && File.Exists(homeB)));
        Expect(handedOff && !File.Exists(first) && !File.Exists(second) &&
            File.Exists(Combine(reopened.WorldPath(other.Id), "client", a.Path)),
            "switching borrowers returns both assets before reserving the next checkout");
        reopened.ReturnAssets();
    }

    private void CheckCompactionRecovery()
    {
        var library = Combine(temp, "compaction-library");
        var id = NewId();
        FileRecord a, b;
        string srcA, srcB, aliasA, aliasB, home;
        using (var v = new Vault(library))
        {
            v.State.Schema = 1;
            a = AssetFixture(v.BasePath(id), 'a');
            b = AssetFixture(v.BasePath(id), 'b');
            var w = RegisterAssets(v, id, [a, b]);
            srcA = v.ReadBaseFile(id, a);
            srcB = v.ReadBaseFile(id, b);
            aliasA = Combine(v.WorldPath(w.Id), "client", a.Path);
            aliasB = Combine(v.WorldPath(w.Id), "client", b.Path);
            if (!SharedAssets.Link(srcA, aliasA)) throw new Exception("missing legacy link");
            File.Copy(srcB, aliasB);
            Fails(v.CompactAssets, "identical content is not proof of a legacy alias");
            Expect(Disk.Read<Library>(Combine(library, "library.json")) is { Schema: 1, Packing: false } &&
                File.Exists(srcA) && File.Exists(aliasA) && File.Exists(aliasB) && !Directory.Exists(Combine(library, "resources")),
                "legacy preflight checks all aliases before publishing the packing marker or moving bytes");
            File.Move(aliasB, aliasB + ".independent");
            if (!SharedAssets.Link(srcB, aliasB)) throw new Exception("missing second legacy link");
            using (File.OpenRead(srcA))
                ExpectLockedWrite(v.CompactAssets, "packing stops on a locked first anchor");
            Expect(Disk.Read<Library>(Combine(library, "library.json")) is { Schema: 2, Packing: true } &&
                File.Exists(srcA) && File.Exists(srcB) && File.Exists(aliasA) && File.Exists(aliasB),
                "packing is durable before the first move and survives a blocked rename");
            // Simulate stopping immediately after moving one anchor and before deleting its old aliases.
            home = v.ReadBaseFile(id, a);
            Directory.CreateDirectory(GetDirectoryName(home)!);
            File.Move(srcA, home);
        }
        using var resumed = new Vault(library, existingOnly: true);
        resumed.CompactAssets();
        Expect(resumed.State is { Schema: 2, Packing: false } && resumed.State.Events.Count(e => e.Task == "整理资料库") == 1 &&
            !File.Exists(srcA) && !File.Exists(srcB) && !File.Exists(aliasA) && !File.Exists(aliasB) &&
            Disk.Sha(home) == a.Sha256 && Disk.Sha(resumed.ReadBaseFile(id, b)) == b.Sha256 &&
            Disk.Sha(aliasB + ".independent") == b.Sha256, "reopening resumes packing, removes only aliases and commits completion once");
    }

    private void CheckExternalRecovery()
    {
        var library = Combine(temp, "external-lifecycle");
        var source = Combine(temp, "external-lifecycle-source");
        var a = AssetFixture(source, 'a', true);
        var b = AssetFixture(source, 'b', true);
        var original = Disk.Child(source, a.Path);
        var id = NewId();
        string first, second;
        using (var v = new Vault(library))
        {
            v.State.Schema = 3;
            var w = RegisterAssets(v, id, [a, b], source);
            first = Combine(v.WorldPath(w.Id), "client", a.Path);
            second = Combine(v.WorldPath(w.Id), "client", b.Path);
            File.Move(Disk.Child(source, b.Path), original + ".away");
            Fails(() => v.ActivateAssets(w, new()), "a missing later external file fails checkout before linking");
            Expect(!v.HoldingLinks && !File.Exists(first) && v.State.ResourceWorld == null,
                "failed idle link preparation releases provisional handles and ownership");
            File.Move(original + ".away", Disk.Child(source, b.Path));
            v.ActivateAssets(w, new());
            v.Reload();
            v.ActivateAssets(v.State.World(w.Id), new());
            Expect(v.HoldingLinks && SharedAssets.SameFile(original, first) && v.ProtectedAssets().Count == 0,
                "reattachment retains the same physical file and excludes external assets from donors");
        }
        // Closing releases locks but leaves the aliases for restart reconciliation.
        File.Move(original, original + ".old");
        File.Copy(original + ".old", original);
        using var reopened = new Vault(library, existingOnly: true);
        var kept = Disk.Files(Combine(library, "recovery")).Single();
        Expect(!reopened.HoldingLinks && reopened.State.ResourceWorld == null && !File.Exists(first) && !File.Exists(second) &&
            SharedAssets.SameFile(kept, original + ".old") && !SharedAssets.SameFile(kept, original) &&
            Disk.Sha(original) == a.Sha256 && Disk.Sha(Disk.Child(source, b.Path)) == b.Sha256,
            "idle restart preserves a replaced alias in recovery and detaches the unchanged one");
    }

    private void CheckStorageRollback()
    {
        using var v = new Vault(Combine(temp, "storage-rollback"));
        v.State.Schema = 3;
        var source = Combine(temp, "storage-source");
        var asset = AssetFixture(source, 's', true);
        var id = NewId();
        RegisterAssets(v, id, [asset], source);
        var index = Combine(v.Location("bases", id), "index.json");
        var before = Disk.Sha(index);
        using (File.OpenRead(Combine(v.Root, "library.json")))
            ExpectLockedWrite(() => v.ChangeStorage(id, false, null, new()), "storage conversion handles a blocked library commit");
        Expect(v.State.Base(id).Linked && Disk.Sha(index) == before && v.ReadBaseFile(id, asset) == Disk.Child(source, asset.Path) &&
            !SharedAssets.Protected(Disk.Child(source, asset.Path)), "failed conversion restores the old index and leaves external ACLs unchanged");
        v.Reload();
        var managed = v.ChangeStorage(id, false, null, new());
        Expect(!managed.Linked && SharedAssets.Protected(v.ReadBaseFile(id, asset)) && Disk.Sha(v.ReadBaseFile(id, asset)) == asset.Sha256 &&
            !SharedAssets.SameFile(v.ReadBaseFile(id, asset), Disk.Child(source, asset.Path)),
            "storage retry reuses a verified independent managed copy");
    }

    // These tests use only file indexes and path queries, without a Vault or a library.json.
    private void CheckPoolFiles()
    {
        var root = Combine(temp, "standalone-pool");
        var source = Combine(temp, "standalone-source");
        var work = new Work(internet: false);
        var a = AssetFixture(source, 'a', true);
        var b = AssetFixture(source, 'b', true);
        var shared = new ClientBase("one", "version", "build", Standalone.Channel, source, "package", "",
            a.Bytes + b.Bytes, a.Bytes + b.Bytes, 2);
        var other = shared with { Id = "two", Bytes = a.Bytes, SharedBytes = a.Bytes, Count = 1 };
        var external = other with { Id = "external", Linked = true };
        var bases = new[] { shared, other, external };
        var w = new World("world", "test", 0, new(shared.Id, "", "", "CN", "info", []), "", Shared: shared.SharedBytes);
        string Base(string id) => Combine(root, "bases", id);
        var paths = new AssetFiles(root, Base, id => Combine(root, "worlds", id), id => id == shared.Id ? [a, b] : [a]);
        var pool = new ResourcePool(paths, id => bases.Single(x => x.Id == id), _ => w);
        var stage = Combine(root, "incoming");
        var stagedA = AssetFixture(stage, 'a', true);
        Fails(() => pool.Import(stage, [stagedA], 2), "pool refuses an unprotected incoming file");
        Expect(File.Exists(Disk.Child(stage, a.Path)) && !File.Exists(paths.Pool(a)), "rejected import preserves the original");
        Fails(() => paths.Pool(a with { Path = "rf4_x64.exe" }), "program files cannot be routed into the resource pool");
        Fails(() => paths.Pool(a with { Sha256 = new string('z', 64) }), "pool paths require hexadecimal digests");
        var files = new List<FileRecord> { a with { Shared = false }, b with { Shared = false } };
        foreach (var f in files) Put(Base(shared.Id), f.Path, File.ReadAllText(Disk.Child(source, f.Path)));
        AssetReuse.Optimize(paths, shared.Id, files, work);
        pool.Import(Base(shared.Id), files, 1);
        Expect(files.All(f => f.Shared && SharedAssets.Protected(paths.Base(shared.Id, f))) && !File.Exists(paths.Pool(a)),
            "optimization verifies and protects files while schema one retains base locations");
        pool.Import(Base(shared.Id), files, 2);
        var incoming = Disk.Child(stage, a.Path);
        File.WriteAllText(incoming, "different");
        Fails(() => pool.Import(stage, [a], 2), "pool import checks independent content before deduplication");
        Expect(File.ReadAllText(incoming) == "different" && Disk.Sha(paths.Pool(a)) == a.Sha256,
            "a digest conflict preserves both the staged and protected files");
        File.Copy(Disk.Child(source, a.Path), incoming, true);
        pool.Import(stage, [a], 2);
        Expect(!File.Exists(incoming) && Disk.Sha(paths.Pool(a)) == a.Sha256, "equal verified staged bytes reuse the protected file");
        pool.Checkout(w, work);
        var alias = paths.Client(w.Id, a);
        var refs = pool.References(bases, 3, w.Id);
        Expect(refs[alias].SequenceEqual([shared.Id, other.Id]) && refs.Count == 2 &&
            pool.Resolve(external.Id, a, 3, w.Id) == Disk.Child(source, a.Path) &&
            pool.Resolve(other.Id, b with { Sha256 = a.Sha256 }, 3, w.Id) != paths.Client(w.Id, b),
            "only matching managed paths and digests follow the current borrower across bases");
        pool.Return(w);
        var conversion = new StorageConversion(paths, 3);
        var (updated, retire) = conversion.Prepare(shared, shared with { Linked = true }, files,
            pool.References(bases, 3, null), stage, work);
        Expect(retire.SequenceEqual([paths.Pool(b)]) && File.Exists(paths.Pool(a)) && File.Exists(paths.Pool(b)) &&
            Disk.Digest(updated) == Disk.Digest(files) && updated[0].VerifiedWrite == a.VerifiedWrite,
            "link conversion proposes only the last reference for retirement and defers all deletion");
        Expect(!File.Exists(Combine(root, "library.json")) && !File.Exists(Combine(Base(shared.Id), "index.json")),
            "pool, reuse and conversion components never publish library state or indexes");
    }

    private void CheckLinkSession()
    {
        var root = Combine(temp, "standalone-links");
        var source = Combine(temp, "link-originals");
        var a = AssetFixture(source, 'x', true);
        var b = AssetFixture(source, 'y', true);
        var originals = new[] { a, b };
        var records = originals;
        var client = new ClientBase("base", "version", "build", Standalone.Channel, source, "package", "",
            a.Bytes + b.Bytes, a.Bytes + b.Bytes, 2, Linked: true);
        var paths = new AssetFiles(root, _ => throw new Exception("unexpected base copy"),
            id => Combine(root, "worlds", id), _ => records);
        var work = new Work(internet: false);
        var x = Disk.Child(source, a.Path);
        var y = Disk.Child(source, b.Path);
        var target = paths.Client("test", a);
        using var links = new ExternalLinks(paths);
        Fails(() => paths.Linked(2, client, a), "older schema cannot resolve a linked source");
        Fails(() => paths.Linked(3, client with { Source = Combine(root, "inside") }, a),
            "linked sources cannot be directories inside the library");
        records = [a, b with { Sha256 = a.Sha256, VerifiedWrite = 0 }];
        Fails(() => links.Attach("test", client, 3, work), "all sources must validate before the first external link is installed");
        using (File.OpenWrite(x))
            Expect(!links.HoldingLinks && !File.Exists(target), "a failed first attachment releases earlier source handles");
        records = originals;
        links.Attach("test", client, 3, work);
        records = [a, b with { Sha256 = a.Sha256, VerifiedWrite = 0 }];
        Fails(() => links.Attach("test", client, 3, work), "reconnection checks the entire current index");
        ExpectLockedWrite(() => File.OpenWrite(x).Dispose(), "failed reconnection keeps the original session's first lock");
        ExpectLockedWrite(() => File.OpenWrite(y).Dispose(), "failed reconnection keeps the original session's last lock");
        Expect(links.HoldingLinks && SharedAssets.SameFile(target, x), "reconnection failure keeps existing aliases attached");
        records = originals;
        links.Detach("test", client, 3);
        using (File.OpenWrite(y))
            Expect(!links.HoldingLinks && !File.Exists(target) && !File.Exists(paths.Client("test", b)) &&
                !SharedAssets.Protected(x), "detachment removes only aliases and releases locks without protecting the external source");
    }
}
