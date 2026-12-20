using System.Text.Json;
using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private void CheckMoveExtras()
    {
        using var v = new Vault(Combine(temp, "move-extras-library"));
        var extrasOnly = Combine(temp, "extras-only-client");
        Put(extrasOnly, "package.conf", Vault.GameVersion);
        Put(extrasOnly, "rf4_x64.exe", "fixture");
        Put(extrasOnly, "_official_backup/Hub-Extras-" + Guid.NewGuid().ToString("N") + "/BepInEx/sample.txt", "archived");
        var direct = v.Scan(extrasOnly, false, null, new Work());
        var withArchive = v.Scan(extrasOnly, true, null, new Work());
        Expect(!withArchive.WithBackup && withArchive.Reference == direct.Reference &&
            withArchive.Build == direct.Build && withArchive.Checks.SequenceEqual(direct.Checks),
            "Hub extras alone do not change the client reference");
        Put(extrasOnly, "_official_backup/rf4_x64.exe", "original");
        var originals = v.Scan(extrasOnly, true, null, new Work());
        Expect(originals.WithBackup && originals.Checks.Any(c => c.Path == "rf4_x64.exe" && c.FromBackup),
            "legacy originals still participate when present alongside a Hub archive");
        var game = Combine(temp, "move-extras-game");
        var session = new HubSession(v, p => p, "test", false, "");
        ScanResult Call(string action, object args, Work? work = null) =>
            (ScanResult)session.Execute(action, JsonSerializer.SerializeToElement(args), work ?? new()).GetAwaiter().GetResult()!;
        ScanResult ScanGame() => Call("scan", new { path = game });
        ExtraBackupPlan Plan() => ScanGame().ExtraBackup ?? throw new Exception("No backup plan");
        ScanResult Move(ExtraBackupPlan plan, Work? work = null) => Call("moveExtras", new { token = plan.Token }, work);
        string[] files = ["BepInEx/plugins/sample.dll", "doorstop_config.ini", "winhttp.dll", "Mods/OFCM/map/info.json",
            "rf4_x64_Data/il2cpp_data/Metadata/global-metadata.dat"];
        foreach (var rel in files) Put(game, rel, rel);
        bool Intact(string dir) => files.All(rel => File.ReadAllText(Disk.Child(dir, rel)) == rel);
        Expect(ScanGame().ExtraBackup == null, "unrecognized directory has no move action");
        Put(game, "rf4_x64.exe", "fixture");
        Put(game, "package.conf", Vault.GameVersion);
        Put(game, "Mods/other.txt", "unrelated");
        Put(game, "version.dll", "diagnostic only");
        Put(game, "_official_backup/winhttp.dll", "legacy");
        Expect(Call("scan", new { path = game, backup = true }).ExtraBackup == null, "legacy scan stays read-only");
        var steamGame = Combine(temp, "steam-api-policy");
        Put(steamGame, "package.conf", Vault.GameVersion);
        Put(steamGame, "rf4_diag/rf4_diag.exe", "marker");
        ScanResult SteamScan(bool old) => v.Scan(steamGame, old, null, new Work());
        bool NoDllCheck(ScanResult check) => check.Checks.Count > 0 &&
            !check.Checks.Any(c => c.Path.Equals("steam_api64.dll", StringComparison.OrdinalIgnoreCase));
        var plain = SteamScan(false);
        Expect(plain.Reference == "steam-win64" && NoDllCheck(plain) && plain.Verdict != "removeSteamApi",
            "Steam without API DLL has no missing-file finding");
        Put(steamGame, "_official_backup/steam_api64.dll", "legacy");
        var legacy = SteamScan(true);
        Expect(legacy.WithBackup && NoDllCheck(legacy) && legacy.Verdict != "removeSteamApi",
            "archived Steam API DLL never blocks scanning");
        Put(steamGame, "Steam_API64.DLL", "fixture only");
        Expect(SteamScan(false).Verdict == "removeSteamApi" && SteamScan(true).Verdict == "removeSteamApi",
            "only an installed Steam API DLL requires removal, including with originals selected");
        Fails(() => v.ImportBase(plain, new Work()), "import rechecks the current DLL state");
        var stale = Plan();
        var changed = Plan();
        Fails(() => Move(stale), "old confirmation cannot move a newer selection");
        Put(game, "rf4_ext.dll", "legacy");
        Fails(() => Move(changed), "new traces invalidate confirmation");
        var conflict = Plan();
        Put(conflict.Destination, "old.txt", "existing");
        Fails(() => Move(conflict), "backup collision leaves all sources intact");
        Expect(Intact(game) && File.ReadAllText(Combine(conflict.Destination,"old.txt")) == "existing",
            "existing backup not overwritten");

        using var stop = new CancellationTokenSource();
        var cancel = Plan();
        try
        {
            Move(cancel, new Work(p => { if (p.Item == "doorstop_config.ini") stop.Cancel(); }, stop.Token));
            throw new Exception("Move was not cancelled");
        }
        catch (OperationCanceledException) { }
        Expect(Intact(game), "cancel rolls back a moved folder and file");
        Fails(() => Move(cancel), "failed request consumes the confirmation");

        var link = Combine(game, "Mods", "OFCM", "linked");
        if (OperatingSystem.IsWindows())
        {
            var held = Disk.Child(game, "winhttp.dll");
            var locked = ScanGame();
            using (var handle = File.Open(held, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Fails(() => v.MoveExtras(locked, new Work()),
                    "a persistent sharing lock stops the move");
            }
            Expect(Intact(game) && !File.Exists(Combine(locked.ExtraBackup!.Destination, "winhttp.dll")),
                "locked file rolls back preceding items and keeps old backup");

            // A junction exercises reparse-point rejection without requiring developer mode.
            var start = new System.Diagnostics.ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true };
            start.Environment["HUB_TEST_LINK"] = link;
            start.Environment["HUB_TEST_TARGET"] = v.Root;
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-Command");
            start.ArgumentList.Add("New-Item -ItemType Junction -Path $env:HUB_TEST_LINK -Target $env:HUB_TEST_TARGET -ErrorAction Stop | Out-Null");
            using var process = System.Diagnostics.Process.Start(start)!;
            Expect(process.WaitForExit(15000) && process.ExitCode == 0, "create isolated junction");
        }
        else Directory.CreateSymbolicLink(link, v.Root);
        try { Fails(() => Move(Plan()), "reject nested links before moving any files"); }
        finally { Directory.Delete(link); }

        var helperPlan = Plan();
        var mask = Vault.ExtraMask(helperPlan);
        Fails(() => Vault.RunExtraBackup(game, "../outside", mask), "helper rejects forged path tokens");
        Fails(() => Vault.RunExtraBackup(game, helperPlan.Token, "11110"), "helper rejects changed selection");
        Fails(() => Vault.RunExtraBackup(game, conflict.Token, mask), "helper refuses existing backups");
        Expect(Intact(game), "invalid helper requests do not move any files");

        // Simulate a denied move after the first successful rename and verify rollback before consent.
        Work DeniedMove() => new Work(p =>
        {
            if (p.Item == "BepInEx") throw new UnauthorizedAccessException("denied fixture");
        });
        var denied = ScanGame();
        int prompts = 0;
        Fails(() => v.MoveExtras(denied, DeniedMove(), (root, backup, _) =>
        {
            prompts++;
            Expect(root == game && backup == denied.ExtraBackup && Intact(game) && !Path.Exists(backup.Destination),
                "permission prompt sees the confirmed plan after full rollback");
            throw new HubError("declined");
        }), "declining permission cancels the retry");
        Expect(prompts == 1 && Intact(game), "no lost files or repeated attempts on refusal");

        if (OperatingSystem.IsWindows())
        {
            // Exercise the real CreateDirectory error seen in protected Steam libraries.
            var parent = new DirectoryInfo(Combine(game, "_official_backup"));
            var restricted = parent.GetAccessControl();
            using var user = System.Security.Principal.WindowsIdentity.GetCurrent();
            var rule = new System.Security.AccessControl.FileSystemAccessRule(user.User!,
                System.Security.AccessControl.FileSystemRights.CreateDirectories,
                System.Security.AccessControl.AccessControlType.Deny);
            restricted.AddAccessRule(rule);
            var blocked = ScanGame();
            bool asked = false;
            try
            {
                parent.SetAccessControl(restricted);
                Fails(() => v.MoveExtras(blocked, new Work(), (root, backup, _) =>
                {
                    asked = true;
                    Expect(!Path.Exists(backup.Destination) && Intact(root), "denied backup creation leaves sources intact");
                    throw new HubError("declined");
                }), "protected backup parent asks before elevation");
            }
            finally
            {
                restricted.RemoveAccessRuleSpecific(rule);
                parent.SetAccessControl(restricted);
            }
            Expect(asked && Intact(game), "Windows write denial reaches consent handler");

        }

        var adminScan = ScanGame();
        var adminPlan = adminScan.ExtraBackup!;
        var refreshed = v.MoveExtras(adminScan, DeniedMove(), (root, backup, _) =>
        {
            prompts++;
            Vault.RunExtraBackup(root, backup.Token, Vault.ExtraMask(backup));
        });
        Expect(prompts == 2 && Intact(adminPlan.Destination) && !refreshed.Extras.Intersect(adminPlan.Items).Any(),
            "accepted retry moves exactly the confirmed items and rescans");
        foreach (var rel in files) Put(game, rel, rel);

        var plan = Plan();
        var result = Move(plan);
        Expect(plan.Items.Length == 5 && Intact(plan.Destination) && plan.Items.All(rel => !Path.Exists(Disk.Child(game, rel))),
            "move five approved items with their original relative paths and contents");
        Expect(result.Extras.ToHashSet().SetEquals(["version.dll", "rf4_ext.dll"]) && result.Verdict == "different" &&
            File.ReadAllText(Combine(game, "Mods", "other.txt")) == "unrelated" &&
            File.ReadAllText(Combine(game, "_official_backup", "winhttp.dll")) == "legacy",
            "rescan still reports core differences and leaves other files and legacy originals untouched");
        Fails(() => Move(plan), "successful confirmation cannot be replayed");
        Put(game, "winhttp.dll", "new");
        var again = Plan();
        Move(again);
        Expect(again.Destination != plan.Destination && Intact(plan.Destination) &&
            File.ReadAllText(Combine(again.Destination, "winhttp.dll")) == "new", "second backup preserves the first");
    }
}
