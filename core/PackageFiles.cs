using System.Text.Json.Nodes;

namespace Rf4Hub;

// A per-operation view of the current library. No file deployment or state writes.
internal class PackageFiles(Func<string, Package> resolve, Func<string, IReadOnlyList<FileRecord>> index,
    Func<string, string> packagePath)
{
    protected string Original(Package package, string relative) => Disk.Child(packagePath(package.Id), relative);

    internal Package Get(string id) => resolve(id);

    internal IReadOnlyList<FileRecord> CheckedIndex(Package package, string error)
    {
        var files = index(package.Id);
        Require(Disk.Digest(files) == package.Digest, error);
        return files;
    }

    internal HashSet<string> Companions(Setup setup)
    {
        var paths = new HashSet<string>(CI);
        foreach (var slot in setup.Mods.Where(x => x.Enabled))
        {
            var p = resolve(slot.PackageId);
            if (p.Mod?.ClientBundle != true) continue;
            var files = CheckedIndex(p, "组合包索引已变化。");
            foreach (var f in files)
            {
                if (f.Path.StartsWith(ModBundle.Root(p.Mod) + "/", StringComparison.Ordinal)) continue;
                Require(ModBundle.IsCompanion(f.Path) && paths.Add(f.Path), "组合包路径冲突：" + f.Path);
            }
        }
        return paths;
    }

    internal IReadOnlyList<FileRecord> ValidateManifest(Package p, Slot slot, string directory)
    {
        string rel = "mod.json";
        var file = Combine(directory, rel);
        var m = p.Mod!;
        Disk.NoLinks(file);
        Require(File.Exists(file) && new FileInfo(file).Length <= 1 << 20, m.Name + " 配置丢失或大小异常，请修复文件。");
        if (m.ClientBundle) rel = ModBundle.Root(m) + "/" + rel;
        var original = Original(p, rel);
        var entries = index(p.Id);
        Require(Disk.Digest(entries) == p.Digest && entries.Single(x => x.Path == rel).Sha256 == Disk.Sha(original),
            m.Name + " 的原始包已发生变化，请重新导入。");
        var expected = Disk.Read<JsonObject>(original);
        if (WorldDeployment.OverrideManifest(slot, m))
            WorldDeployment.UpdateManifest(expected, slot);
        Require(JsonNode.DeepEquals(expected, Disk.Read<JsonObject>(file)),
            m.Name + " 的运行清单与选定搭配不同，请修复文件。");
        return entries;
    }

    internal IReadOnlyList<FileRecord> ModEntries(Package p, IReadOnlyList<FileRecord>? verified = null)
    {
        var entries = verified ?? index(p.Id);
        if (p.Mod?.ClientBundle != true) return entries;
        var prefix = ModBundle.Root(p.Mod) + "/";
        return entries.Where(f => f.Path.StartsWith(prefix, StringComparison.Ordinal))
            .Select(f => f with { Path = f.Path[prefix.Length..] }).ToList();
    }
}
