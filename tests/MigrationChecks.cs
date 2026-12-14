using Rf4Hub;
using static System.IO.Path;
using static Rf4Hub.Guard;
using static Scenarios;

// Opt-in only. Read an existing Hub backup and installed packages, never open the user's vault for writes.
internal static class MigrationChecks
{
    public static void Run(string root)
    {
        var input = Disk.Input(root);
        var state = Disk.Read<Library>(Combine(input, "library.json"));
        var sample = state.Backups.Last(b => state.Package(b.Setup.ServerId).Kind == "enhanced");
        var enhanced = state.Package(sample.Setup.ServerId);
        var stock = state.Packages.First(p => p.Kind == "server" && p.Version == enhanced.Version.Split('+')[0]);
        var temp = Combine(GetTempPath(), "hub-check-migration-" + NewId());
        var work = new Work();
        try
        {
            using var v = new Vault(temp);
            foreach (var p in new[] { stock, enhanced })
            {
                Disk.CopyTree(Disk.Child(input, "packages/" + p.Id), v.Location("packages",p.Id), work, "测试副本");
                v.State.Packages.Add(p);
            }
            var id = NewId();
            Directory.CreateDirectory(v.BasePath(id));
            var exe = Combine(v.BasePath(id), "rf4_x64.exe");
            File.WriteAllText(exe, "fixture");
            var record = new FileRecord("rf4_x64.exe", 7, Disk.Sha(exe));
            Disk.Write(Combine(v.Location("bases", id), "index.json"), new[] { record });
            v.State.Bases.Add(new(id, stock.GameVersion, "test","test","test","test",Now(),7,0,1));
            var plain = new Setup(id, stock.Id, "", "CN", "info", []);
            var plus = plain with { ServerId = enhanced.Id };
            var source = v.Create("source", 3, plus, work);
            var target = v.Create("target", 4, plain, work);
            var sourceDb = Configuration.Db(v.WorldPath(source.Id));
            var targetDb = Configuration.Db(v.WorldPath(target.Id));
            var point = sample with { WorldId = source.Id, Setup = plus };
            Disk.CopyTree(Disk.Child(input,"saves/" + point.Id),v.Location("saves",point.Id),work, "测试副本");
            v.State.Backups.Add(point);
            v.CheckBackup(point.Id, work);
            var backupRequest = new TransferRequest(source.Id, point.Id, target.Id, "copy", "backup copy");
            var trial = v.PreviewTransfer(backupRequest, work);
            Expect(trial.Removed == 15 && trial.Players > 0 && !v.HasSave(target.Id), "WAL backup preflight strips only overlay tables");
            var copy = v.ApplyTransfer(backupRequest,trial.Stamp,"",work);
            Expect(v.HasSave(copy.Id) && !v.HasSave(target.Id), "copy leaves source and target untouched");
            Seed(Combine(v.WorldPath(copy.Id), "server"));
            Disk.CopyTree(v.SavePath(point.Id), GetDirectoryName(sourceDb)!, work, "测试副本");
            Seed(Combine(v.WorldPath(target.Id), "server"));
            string Bindings(string worldId) => Combine(v.WorldPath(worldId), "hub-state", "item-bindings.json");
            var sourceMap = Bindings(source.Id);
            var targetMap = Bindings(target.Id);
            const string original = """
                {"schema":1,"nextCandidate":142,"items":[{"contentId":"demo.rod","systemId":"demo_rod","numericId":141}]}
                """;
            var other = original.Replace("rod", "float");
            Directory.CreateDirectory(GetDirectoryName(sourceMap)!);
            Directory.CreateDirectory(GetDirectoryName(targetMap)!);
            File.WriteAllText(sourceMap, original);
            File.WriteAllText(targetMap, other);
            using (var db = new SaveDatabase(sourceDb))
            {
                db.Run("INSERT INTO profile(uid,name) VALUES(97301121,'migration-test')");
                db.Run("INSERT INTO gw_account(userid,username,password_sha1) VALUES(97301121,'migration-test','fixture')");
            }
            var request = new TransferRequest(source.Id, "", target.Id, "replace", "");
            var check = v.PreviewTransfer(request,work);
            Expect(check.Players == trial.Players + 1 && check.Accounts == trial.Accounts + 1, "all profiles and accounts counted");
            Fails(() => v.ApplyTransfer(request,check.Stamp,"wrong",work), "explicit overwrite confirmation");
            var hash = Disk.Sha(targetDb);
            using (var db = new SaveDatabase(sourceDb))
                db.Run("UPDATE profile SET name='changed' WHERE uid=97301121");
            Fails(() => v.ApplyTransfer(request,check.Stamp,target.Name,work), "reject stale preflight");
            Expect(Disk.Sha(targetDb) == hash, "stale preview did not write target");
            check = v.PreviewTransfer(request,work);
            var interrupt = new Work(p => { if (p.Stage == "验证整服存档") throw new HubError("rollback"); });
            Fails(() => v.ApplyTransfer(request,check.Stamp,target.Name,interrupt), "interrupt after file swap");
            Expect(Disk.Sha(targetDb) == hash, "original target restored");
            Expect(File.ReadAllText(targetMap) == other, "rollback restores the original target allocator");
            var done = v.ApplyTransfer(request,check.Stamp,target.Name,work);
            v.CheckBackup(done.BackupId!,work);
            Expect(File.ReadAllText(targetMap) == original &&
                File.ReadAllText(Combine(v.SavePath(done.BackupId!), "hub-ofcm-bindings.json")) == other,
                "whole-save replacement moves the source allocator and backs up the old one");
            using (var db = new SaveDatabase(targetDb))
            {
                Expect(db.Count("profile")==check.Players && !db.Tables().Any(x=>x.Contains("ofcm")) &&
                    db.One("SELECT userid FROM gw_account WHERE username='migration-test'")=="97301121" &&
                    db.Count("gw_handoff")==0, "multiplayer identity intact on stock, no overlay or live handoff");
            }
            var reverse = new TransferRequest(target.Id,"",source.Id,"copy","up");
            var back = v.PreviewTransfer(reverse,work);
            Expect(back.Players == check.Players, "stock to enhanced seed");
            var same = new TransferRequest(source.Id,"",v.Create("second enhanced",5,plus,work).Id,"copy","same");
            var compatible = v.PreviewTransfer(same,work);
            Expect(compatible.KeepOverlay,"matching enhanced setup retains overlay");
            var cloned = v.ApplyTransfer(same,compatible.Stamp,"",work);
            Expect(File.ReadAllText(Bindings(cloned.Id)) == original, "new environment retains source reservations");
            using (var db = new SaveDatabase(Configuration.Db(v.WorldPath(cloned.Id))))
                Expect(db.Tables().Contains("ofcm_mod_state") && db.Count("profile") == check.Players,
                    "enhanced copy preserves the overlay and both players");
            var sql = request with { Mode="sql" };
            File.WriteAllText(targetMap, other);
            var pair = v.TransferPlayers(sql, work);
            var from = pair.Sources.Single(x => x.Id != "97301121");
            sql = sql with { FromUid=from.Id, ToUid="97301121" };
            using (var db = new SaveDatabase(targetDb))
                db.Run("UPDATE profile SET level=7,silver=30304 WHERE uid=97301121");
            var beforeCount = v.State.Worlds.Count;
            var test = v.PreviewTransfer(sql,work);
            Expect(test.ClientBytes == 0 && test.BackupBytes > 0 && test.Additional == test.Bytes + test.BackupBytes - test.ReplacedBytes,
                "SQL preview counts backup and net save delta only");
            var updated = v.ApplyTransfer(sql,test.Stamp,target.Name,work);
            v.CheckBackup(updated.BackupId!,work);
            Expect(File.ReadAllText(targetMap) == other && File.ReadAllText(sourceMap) == original,
                "SQL player migration leaves both item allocators intact");
            using (var db = new SaveDatabase(targetDb))
            {
                Expect(db.Count("profile")==check.Players && v.State.Worlds.Count == beforeCount &&
                    db.One("SELECT level FROM profile WHERE uid=97301121")==from.Level.ToString() &&
                    db.One("SELECT silver FROM profile WHERE uid=97301121")=="30304" &&
                    db.One("SELECT userid FROM gw_account WHERE username='migration-test'")=="97301121",
                    "SQL migrates a single player across UIDs without changing account, money or world count");
            }
            Fails(() => v.PreviewTransfer(sql with { ToUid="0" },work), "unknown player rejected");
            File.Delete(sourceMap);
            var legacy = v.PreviewTransfer(request,work);
            v.ApplyTransfer(request,legacy.Stamp,target.Name,work);
            Expect(!File.Exists(targetMap), "a legacy whole save cannot inherit unrelated target reservations");
            v.CheckBackup(point.Id,work);
        }
        finally { Disk.Remove(GetTempPath(),temp); }
    }
}
