namespace Rf4Hub;

public sealed partial class Vault
{
    private static string BundleRoot(ModInfo m) => "Mods/OFCM/" + m.Id;
    private static bool IsCompanion(string path)
    {
        var parts = path.Split('/');
        return (parts.Length >= 3 && parts[0] == "Tools" && !CI.Equals(parts[1], "ofcm")) ||
            (parts.Length >= 4 && parts[0] == "BepInEx" && parts[1] == "plugins" && !CI.Equals(parts[2],"OFCM"));
    }
    private HashSet<string> Companions(Setup setup)
    {
        var paths = new HashSet<string>(CI);
        foreach (var slot in setup.Mods.Where(x => x.Enabled))
        {
            var p = State.Package(slot.PackageId);
            if (p.Mod?.ClientBundle != true) continue;
            var index = Index("packages",p.Id);
            Require(Disk.Digest(index)==p.Digest,"组合包索引已变化。");
            foreach (var f in index)
            {
                if (f.Path.StartsWith(BundleRoot(p.Mod)+"/", StringComparison.Ordinal)) continue;
                Require(IsCompanion(f.Path) && paths.Add(f.Path), "组合包路径冲突：" + f.Path);
            }
        }
        return paths;
    }
    private List<FileRecord> ModEntries(Package p)
    {
        var entries = Index("packages",p.Id);
        if (p.Mod?.ClientBundle != true) return entries;
        var prefix = BundleRoot(p.Mod) + "/";
        return entries.Where(f => f.Path.StartsWith(prefix, StringComparison.Ordinal))
            .Select(f => f with {Path=f.Path[prefix.Length..]}).ToList();
    }
}
