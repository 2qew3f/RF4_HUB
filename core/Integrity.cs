namespace Rf4Hub;

// Return the verified inventories so content checks use the same files that
// authorized the program paths. Do not read a second, unchecked index.
internal sealed class WorldLayout(PackageFiles packages, WorldAssets assets)
{
    internal (IReadOnlyList<FileRecord> Server, IReadOnlyList<FileRecord> Framework) Check(
        World world, string root, IReadOnlyList<FileRecord> gameFiles, Work work)
    {
        var client = Combine(root, "client");
        var server = Combine(root, "server");
        var setup = world.Setup;
        Disk.NoLinks(client);
        Disk.NoLinks(Combine(server, "data"));
        assets.CheckLayout(world, client, gameFiles, work);
        var clientAllowed = gameFiles.Select(f => f.Path).ToHashSet(CI);
        var service = packages.CheckedIndex(packages.Get(setup.ServerId), "服务端索引变化，请检查资料库。");
        IReadOnlyList<FileRecord> framework = [];
        if (setup.HasClient)
        {
            framework = packages.CheckedIndex(packages.Get(setup.FrameworkId), "客户端框架索引变化，请检查资料库。");
            clientAllowed.UnionWith(framework.Select(f => f.Path));
            if (framework.Any(f => OfcmInventory.SceneFile(f.Path)))
            {
                var runtime = Disk.Child(client, OfcmInventory.Scene);
                Require(Directory.Exists(runtime), "缺少 OFCM 独立场景工具。");
                Disk.NoLinks(runtime);
                foreach (var file in Disk.Files(runtime))
                    Require(clientAllowed.Contains(Disk.Rel(client, file)), "发现额外的场景运行文件：" + Disk.Rel(client, file));
            }
        }
        clientAllowed.UnionWith(packages.Companions(setup));
        CheckExtras(client, "", clientAllowed, false);
        CheckExtras(client, "BepInEx/plugins", clientAllowed);
        CheckExtras(client, "BepInEx/patchers", clientAllowed);
        CheckExtras(client, "rf4_x64_Data/Plugins", clientAllowed);
        CheckExtras(server, "bin", service.Select(f => f.Path).ToHashSet(CI));
        CheckModFolders(root, setup);
        return (service, framework);
    }

    private void CheckModFolders(string root, Setup setup)
    {
        var enabled = setup.Mods.Where(s => s.Enabled).Select(s => packages.Get(s.PackageId)).ToArray();
        foreach (bool isClient in new[] { true, false })
        {
            string side = isClient ? "client/Mods/OFCM" : ServerModLayout.ModRoot;
            var folder = Disk.Child(root, side);
            if (!Directory.Exists(folder))
                continue;
            var selected = enabled.Where(p => isClient ? p.Mod!.Client : p.Mod!.Server).ToList();
            foreach (var dir in Directory.EnumerateDirectories(folder))
            {
                Disk.NoLinks(dir);
                if (isClient && GetFileName(dir) == ".ofcm")
                {
                    ItemBindings.CheckBindingFolder(dir);
                    continue;
                }
                if (!isClient && ServerModLayout.GatewayData(GetFileName(dir))) continue;
                var package = selected.SingleOrDefault(p => CI.Equals(p.Mod!.Id, GetFileName(dir)));
                Require(package != null, "发现未登记的 Mod 目录：" + GetFileName(dir) + "，请修复或从 Mod 中心重新导入。");
                CheckExtras(dir, "", packages.ModEntries(package).Select(f => f.Path).ToHashSet(CI));
            }
        }
    }

    private static readonly HashSet<string> ProgramExtensions = new(CI)
        { ".exe", ".dll", ".asi", ".com", ".bat", ".cmd", ".ps1", ".scr" };

    private static void CheckExtras(string dir, string relative, HashSet<string> allowed, bool recursive = true)
    {
        var scan = relative == "" ? dir : Disk.Child(dir, relative);
        if (!Directory.Exists(scan))
            return;
        Disk.NoLinks(scan);
        var files = recursive ? Disk.Files(scan) : Directory.EnumerateFiles(scan);
        foreach (var file in files.Where(f => ProgramExtensions.Contains(GetExtension(f))))
            Require(allowed.Contains(Disk.Rel(dir, file)), "发现搭配之外的程序文件：" + Disk.Rel(dir, file) + "，请检查来源或修复文件。");
    }
}
