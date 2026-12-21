namespace Rf4Hub;

// Read-only verification. The caller owns plan validation and any successful
// deep-check timestamp. A quick launch check never writes library metadata.
internal sealed class WorldIntegrity(PackageFiles packages, WorldAssets assets,
    Func<string, IReadOnlyList<FileRecord>> baseIndex, IReadOnlyList<string> loaderTraces)
{
    internal void Check(World world, string root, Work work, bool deep, bool allowRelocation = false)
    {
        var setup = world.Setup;
        var server = packages.Get(setup.ServerId);
        var enhanced = server.Kind == "enhanced";
        if (enhanced)
        {
            var review = new ServerModInspection(packages).Inspect(world, root, work);
            Require(!review.HasChanges, "后台 MOD 已变化，请先在环境配置中核对。");
        }
        var service = Combine(root, "server");
        var client = Combine(root, "client");
        CheckConfiguration(root, service, client, setup, server, allowRelocation);
        var gameFiles = baseIndex(setup.BaseId);
        var layout = new WorldLayout(packages, assets).Check(world, root, gameFiles, work);
        if (deep)
            Disk.VerifyFiles(client, gameFiles, work, "检查游戏文件", f => assets.Resolve(world, client, f));
        else
            CheckStamps(world, root, client, gameFiles);

        var binaries = layout.Server.Where(x =>
            (x.Path.StartsWith("bin/") && x.Path.EndsWith(".exe") &&
                (!Archives.ServerLogin(x.Path) || File.Exists(Disk.Child(service, x.Path)))) ||
            (deep && x.Path == "server_data/static.sqlite3"));
        Disk.VerifyFiles(service, binaries.ToArray(), work, "检查服务组件");
        if (setup.HasClient)
        {
            Configuration.CheckClient(root, enhanced, setup.Region);
            var runtime = layout.Framework.Where(f => deep || f.Path is "winhttp.dll" or "doorstop_config.ini" ||
                f.Path.StartsWith("BepInEx/plugins/") || OfcmInventory.SceneFile(f.Path));
            Disk.VerifyFiles(client, runtime.ToArray(), work, "检查框架");
        }
        CheckClientMods(setup, root, client, work, deep);
    }

    private void CheckConfiguration(string root, string service, string client, Setup setup, Package server, bool allowRelocation)
    {
        Require(File.Exists(Configuration.GameExe(root)) && File.Exists(Combine(service, "config.yaml")),
            "客户端或服务端不完整，请从资料库重建副本。");
        var yaml = Configuration.CheckDataRoot(service);
        // A component change may rebase its own moved path. The post-swap check is strict.
        var gamePath = Configuration.Get(yaml, "launcher", "game_path");
        Require(CI.Equals(gamePath, Configuration.GameExe(root)) ||
            (allowRelocation && Configuration.IsManagedClient(root, gamePath)),
            "登录配置指向其他客户端，请修复环境。");
        Configuration.CheckLocal(yaml, setup, server.Kind == "enhanced", Configuration.AllowedApis(server));
        if (!setup.HasClient)
            Require(!loaderTraces.Any(x => Path.Exists(Disk.Child(client, x))), "无扩展环境出现额外加载器。");
    }

    private void CheckStamps(World world, string root, string client, IReadOnlyList<FileRecord> clientFiles)
    {
        var stamps = Disk.Read<List<LocalStamp>>(Combine(root, "client-files.json"));
        Require(stamps.Count == clientFiles.Count, "游戏文件索引不完整。");
        var expected = clientFiles.ToDictionary(f => f.Path, CI);
        foreach (var stamp in stamps)
        {
            Require(expected.Remove(stamp.Rel, out var reference) && reference.Bytes == stamp.Length, "游戏记录与基底不符。");
            if (assets.IsShared(world, reference))
                continue;
            var path = Disk.Child(client, stamp.Rel);
            Disk.NoLinks(path);
            var info = new FileInfo(path);
            Require(info.Exists && info.Length == stamp.Length, "游戏文件缺失或大小变化：" + stamp.Rel);
            if (info.LastWriteTimeUtc.Ticks != stamp.Modified)
                Require(Disk.Sha(path) == reference.Sha256, "游戏文件发生变化：" + stamp.Rel);
        }
    }

    private void CheckClientMods(Setup setup, string root, string client, Work work, bool deep)
    {
        foreach (var slot in setup.Mods.Where(x => x.Enabled))
        {
            var package = packages.Get(slot.PackageId);
            var mod = package.Mod!;
            if (!mod.Client) continue;
            var folder = Disk.Child(root, "client/Mods/OFCM/" + mod.Id);
            var files = packages.ValidateManifest(package, slot, folder);
            var manifest = mod.ClientBundle ? ModBundle.Root(mod) + "/mod.json" : "mod.json";
            var selected = files.Where(x => x.Path != manifest && (deep ||
                x.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || x.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)));
            Disk.VerifyFiles(mod.ClientBundle ? client : folder, selected.ToArray(), work, "检查 Mod");
        }
    }
}
