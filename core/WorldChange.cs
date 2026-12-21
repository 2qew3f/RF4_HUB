using static Rf4Hub.ItemBindings;

namespace Rf4Hub;

// One checked change. A staged path missing from "new" intentionally removes
// the outgoing file. Only Vault.Swap may move the live files or write a journal.
internal sealed class WorldChange
{
    private readonly DeploymentPackages packages;
    private readonly WorldDeployment deployment;
    private readonly Setup before;
    private readonly Setup proposed;
    private bool ClientChanged => before.FrameworkId != proposed.FrameworkId;
    private bool ServerChanged => before.ServerId != proposed.ServerId;
    private bool RegionChanged => !CI.Equals(before.Region, proposed.Region);
    private bool ServerMods { get; }
    internal bool CheckGateway { get; }
    internal bool CheckBefore => ClientChanged || ServerChanged;
    internal bool CheckAfter { get; }
    internal bool ProtectSave { get; }

    internal WorldChange(DeploymentPackages packages, Setup before, ChangeSet plan, bool reconciling)
    {
        this.packages = packages;
        deployment = new WorldDeployment(packages);
        this.before = before;
        proposed = plan.Proposed;
        ServerMods = packages.Get(before.ServerId).Kind == "enhanced" || packages.Get(proposed.ServerId).Kind == "enhanced";
        CheckGateway = ServerMods && !reconciling;
        CheckAfter = CheckBefore || RegionChanged || reconciling;
        ProtectSave = plan.SaveRisk || reconciling;
    }

    internal string[] Stage(string stage, string root, Work work)
    {
        var next = Combine(stage, "new");
        Directory.CreateDirectory(next);
        var paths = new List<string> { "server/config.yaml" };
        StageClient(root, next, paths, work);
        if (ServerChanged) StageServer(stage, root, next, paths, work);
        var previousFiles = packages.Companions(before);
        foreach (var f in packages.Companions(proposed).Union(previousFiles, CI))
        {
            if (ClientChanged && f.StartsWith("BepInEx/", StringComparison.Ordinal)) continue;
            Require(previousFiles.Contains(f) || !Path.Exists(Disk.Child(root, "client/" + f)),
                "已有同名文件，请先检查：" + f);
            paths.Add("client/" + f);
        }
        deployment.StageConfiguration(next, root, root, proposed, work);
        if (before.HasClient || proposed.HasClient)
        {
            StageBindings(root, before, next, proposed, work);
            if (before.HasClient != proposed.HasClient)
                paths.Add(BindingPath(before.HasClient ? proposed : before));
        }
        if (ServerMods) paths.AddRange(ServerModLayout.ModSwaps(root, next));
        return [..paths];
    }

    private void StageClient(string root, string next, List<string> paths, Work work)
    {
        if (ClientChanged)
        {
            // Only swap the loader, never the game tree or linked resources.
            foreach (var rel in new[] { "BepInEx", "dotnet", "winhttp.dll", "doorstop_config.ini", ".doorstop_version" })
            {
                var entry = "client/" + rel;
                Require(before.HasClient || !Path.Exists(Disk.Child(root, entry)), "检测到手动安装的文件，请先移走：" + rel);
                paths.Add(entry);
            }
            bool UsesScene(Setup s) => s.HasClient &&
                packages.Get(s.FrameworkId).ClientFeatures?.Contains("map.primary@1") == true;
            if (UsesScene(before) || UsesScene(proposed))
            {
                const string entry = "client/" + OfcmInventory.Scene;
                Require(UsesScene(before) || !Path.Exists(Disk.Child(root, entry)),
                    "检测到手动安装的文件，请先移走：" + OfcmInventory.Scene);
                paths.Add(entry);
            }
            if (proposed.HasClient) deployment.StageFramework(Combine(next, "client"), proposed, work);
        }
        else if (proposed.HasClient)
            paths.Add(Configuration.OfcmCfg);
        if (proposed.HasClient || before.HasClient) paths.Add("client/Mods/OFCM");
    }

    private void StageServer(string stage, string root, string next, List<string> paths, Work work)
    {
        // Switch process binaries and their provenance together. Keep the world's
        // accounts, certificates, progress and launcher preferences.
        var temp = Combine(stage, "service");
        var files = packages.Deploy(packages.Get(proposed.ServerId), temp, work);
        // The swap journal also removes receipts that only exist on the outgoing side.
        foreach (var name in new[] { "rf4ss-build.json", "rf4ss-core.json", "rf4ss-compatibility.json",
            OfcmRelease.Contract, "ofcm-install.json", "LICENSE-OFCM", "LICENSE-RF4SS" })
        {
            var path = "server/" + name;
            var input = Combine(temp, name);
            if (File.Exists(input)) MoveStagedFile(input, Disk.Child(next, path));
            else if (!File.Exists(Disk.Child(root, path))) continue;
            paths.Add(path);
        }
        // Select from the exact index verified during deployment.
        foreach (var entry in files.Where(x => !Archives.ServerLogin(x.Path) &&
            x.Path.StartsWith("bin/", StringComparison.OrdinalIgnoreCase) &&
            x.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
        {
            var rel = "server/" + entry.Path;
            MoveStagedFile(Disk.Child(temp, entry.Path), Disk.Child(next, rel));
            paths.Add(rel);
        }
    }

    private static void MoveStagedFile(string from, string to)
    {
        Directory.CreateDirectory(GetDirectoryName(to)!);
        File.Move(from, to);
    }
}
