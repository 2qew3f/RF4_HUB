using System.Diagnostics;
using Rf4Hub;
using static System.IO.Path;
using static Rf4Hub.Guard;

internal static class Scenarios
{
    internal static void Expect(bool ok, string name)
    {
        if (!ok)
            throw new InvalidOperationException("Failed: " + name);
        Console.WriteLine("OK " + name);
    }
    internal static void Fails(Action action, string name)
    {
        try
        {
            action();
        }
        catch (HubError) { Expect(true, name); return; }
        throw new InvalidOperationException("Expected a rejection: " + name);
    }
    public static void Seed(string folder)
    {
        var info = new ProcessStartInfo(Combine(folder, "bin", "seed.exe"))
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("RF4_")).ToArray())
            info.Environment.Remove(key);
        using var proc = Process.Start(info)!;
        var text = proc.StandardOutput.ReadToEndAsync();
        var errors = proc.StandardError.ReadToEndAsync();
        proc.WaitForExit();
        if (proc.ExitCode != 0)
            throw new Exception("seed: " + errors.Result[..Math.Min(errors.Result.Length, 320)]);
        Expect(File.Exists(Combine(folder, "data", "rf4server.db")), "independent initialized SQLite save");
    }
    public static void Real(Vault v)
    {
        var work = new Work();
        var pre = v.State.Worlds.Single(x => x.Name == "周末湖畔");
        var seedSetup = pre.Setup with
        {
            Mods = []
        };
        var testId = NewId()[..6];
        var w = v.Create("QA " + testId, 0, seedSetup, work);
        var src = v.WorldPath(w.Id);
        var server = Combine(src, "server");
        Seed(server);
        var db = Configuration.Db(src);
        var before = Disk.Sha(db);
        var saved = v.Backup(w.Id, work);
        v.CheckBackup(saved.Id, work);
        var restored = v.Create("QA 恢复 " + testId, 1, saved.Setup, work, restore: saved.Id);
        var db2 = Configuration.Db(v.WorldPath(restored.Id));
        Expect(Disk.Sha(db2) == before, "restored save matches original");
        using (var test = File.Open(db2, FileMode.Open, FileAccess.Write, FileShare.None))
        {
            Expect(Disk.Sha(db) == before, "database files independent while second save is locked");
        }
        Fails(() => v.ReleaseItem(seedSetup.ServerId), "referenced package cannot be removed");
        var change = v.Change(w.Id, pre.Setup, work);
        var manifest = Combine(src, "client", "Mods", "OFCM", v.State.Package(pre.Setup.Mods[0].PackageId).Mod!.Id, "mod.json");
        Expect(File.Exists(manifest), "real client mod activated");
        var snapshot = v.State.Snapshots.Last();
        var plan = v.ExportPlan(change.Setup);
        var result = v.ResolvePlan(plan);
        Expect(result.Missing.Count == 0 && result.Setup.Mods.Count == 1, "profile round trip");
        var dupe = change.Setup with
        {
            Mods = [.. change.Setup.Mods, .. change.Setup.Mods]
        };
        Expect(v.Plan(dupe).Blocks.Count > 0, "duplicate mod blocked");
        v.Undo(snapshot.Id, work);
        Expect(!File.Exists(manifest) && Disk.Sha(db) == before, "rollback leaves progress untouched");
        v.CheckWorld(w.Id, work, false);
        v.ActivateAssets(w, work);
        var linked = v.Index("bases", seedSetup.BaseId).First(f => f.Shared);
        var f = Disk.Child(Combine(src, "client"), linked.Path);
        bool denied = false;
        try
        {
            using var handle = File.Open(f, FileMode.Open, FileAccess.Write, FileShare.Read);
        }
        catch (UnauthorizedAccessException) { denied = true; }
        Expect(denied, "shared resources deny writes");
        var corrupt = Combine(v.SavePath(saved.Id), "rf4server.db");
        using (var t = new FileStream(corrupt, FileMode.Append))
            t.WriteByte(0);
        Fails(() => v.CheckBackup(saved.Id, work), "corrupt test backup rejected");
        v.RemoveBackup(saved.Id, saved.Name);
        foreach (var item in new[] { w, restored })
        {
            v.RemoveWorld(item.Id, item.Name, work);
            var safety = v.State.Backups.Single(x => x.WorldId == item.Id);
            v.CheckBackup(safety.Id, work);
            v.RemoveBackup(safety.Id, item.Name);
        }
        Expect(Disk.Sha(v.ReadBaseFile(seedSetup.BaseId, linked)) == linked.Sha256, "base survives clone removal");
    }
}
