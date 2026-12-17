namespace Rf4Hub;

public sealed partial class Vault
{
    private void CheckLayout(World w, List<FileRecord> gameFiles, Work work)
    {
        var root = WorldPath(w.Id);
        var client = Combine(root, "client");
        var server = Combine(root, "server");
        var setup = w.Setup;
        Disk.NoLinks(client);
        Disk.NoLinks(Combine(server, "data"));
        if (OperatingSystem.IsWindows() && w.Shared > 0)
        {
            foreach (var entry in gameFiles.Where(f => f.Shared))
            {
                work.Token.ThrowIfCancellationRequested();
                if (State.Schema >= 2)
                {
                    var source = ReadBaseFile(setup.BaseId, entry);
                    var actual = Disk.Child(client, entry.Path);
                    Disk.NoLinks(actual);
                    if (State.Base(setup.BaseId).Linked)
                    {
                        CheckAsset(State.Base(setup.BaseId), entry, source);
                        Require(!Path.Exists(actual) || (State.ResourceWorld == w.Id && SameFile(source,actual)),
                            "外部资源位置发现同名文件：" + entry.Path);
                        continue;
                    }
                    Require(CI.Equals(source, actual) || !Path.Exists(actual), "共享路径出现独立文件，已保留原件：" + entry.Path);
                    RequireAsset(source, entry);
                    continue;
                }
                var path = Disk.Child(client, entry.Path);
                Disk.NoLinks(path);
                Require(File.Exists(path), "缺少共享资源：" + entry.Path);
                using var stream = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                Require(GetFileInformationByHandle(stream, out var file), "无法确认资源共享状态：" + entry.Path);
                if (file.Links > 1)
                    Require(SharedAssets.Protected(path), "共享文件的写保护已变化，请先校验基底：" + entry.Path);
            }
        }
        var clientAllowed = gameFiles.Select(f => f.Path).ToHashSet(CI);
        var service = Index("packages", setup.ServerId);
        Require(Disk.Digest(service) == State.Package(setup.ServerId).Digest, "服务端索引变化，请检查资料库。");
        if (setup.HasClient)
        {
            var framework = Index("packages", setup.FrameworkId);
            Require(Disk.Digest(framework) == State.Package(setup.FrameworkId).Digest, "客户端框架索引变化，请检查资料库。");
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
        clientAllowed.UnionWith(Companions(setup));
        static bool IsProgram(string f) => new[] { ".exe", ".dll", ".asi", ".com", ".bat", ".cmd", ".ps1", ".scr" }.Contains(GetExtension(f), CI);
        static void CheckExtras(string dir, string relative, HashSet<string> allowed, bool deep = true)
        {
            var scan = relative == "" ? dir : Disk.Child(dir, relative);
            if (!Directory.Exists(scan))
                return;
            Disk.NoLinks(scan);
            var files = deep ? Disk.Files(scan) : Directory.EnumerateFiles(scan);
            foreach (var file in files.Where(IsProgram))
                Require(allowed.Contains(Disk.Rel(dir, file)), "发现搭配之外的程序文件：" + Disk.Rel(dir, file) + "，请检查来源或修复文件。");
        }
        CheckExtras(client, "", clientAllowed, false);
        CheckExtras(client, "BepInEx/plugins", clientAllowed);
        CheckExtras(client, "BepInEx/patchers", clientAllowed);
        CheckExtras(client, "rf4_x64_Data/Plugins", clientAllowed);
        CheckExtras(server, "bin", service.Select(f => f.Path).ToHashSet(CI));
        var enabled = setup.Mods.Where(s => s.Enabled).Select(s => State.Package(s.PackageId)).ToArray();
        foreach (bool isClient in new[] { true, false })
        {
            string side = isClient ? "client/Mods/OFCM" : "server/ofcm-mods";
            var folder = Disk.Child(root, side);
            if (!Directory.Exists(folder))
                continue;
            var packages = enabled.Where(p => isClient ? p.Mod!.Client : p.Mod!.Server).ToList();
            foreach (var dir in Directory.EnumerateDirectories(folder))
            {
                Disk.NoLinks(dir);
                if (isClient && GetFileName(dir) == ".ofcm")
                {
                    CheckBindingFolder(dir);
                    continue;
                }
                if (!isClient && GatewayData(GetFileName(dir))) continue;
                var package = packages.SingleOrDefault(p => CI.Equals(p.Mod!.Id, GetFileName(dir)));
                Require(package != null, "发现未登记的 Mod 目录：" + GetFileName(dir) + "，请修复或从 Mod 中心重新导入。");
                CheckExtras(dir, "", ModEntries(package).Select(f => f.Path).ToHashSet(CI));
            }
        }
    }
}
