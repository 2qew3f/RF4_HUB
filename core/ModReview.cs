using static Rf4Hub.ServerModLayout;

namespace Rf4Hub;

public record ModReview(string Stamp, string[] Disabled, string[] Missing, string[] External, string[] Changed,
    string[] Cascade)
{
    public bool HasChanges => Disabled.Length + Missing.Length + External.Length + Changed.Length != 0;
}

internal static class ServerModLayout
{
    internal const string ModRoot = "server/ofcm-mods";
    internal static IReadOnlyList<string> ControlFiles { get; } = [".ofcm-disabled", ".forge-disabled"];

    // The gateway owns its trust store, quarantine, and install journal. Never exchange
    // the whole root on an edit: the same directory can contain all three.
    internal static bool GatewayData(string name) => name.StartsWith(".ofcm-", StringComparison.OrdinalIgnoreCase)
        && !CI.Equals(name, ControlFiles[0]);
    internal static IEnumerable<string> ModFolders(string folder)
    {
        Disk.NoLinks(folder);
        if (!Directory.Exists(folder)) yield break;
        foreach (var dir in Directory.EnumerateDirectories(folder))
        {
            Disk.NoLinks(dir);
            var name = GetFileName(dir);
            if (!GatewayData(name)) yield return name;
        }
    }
    internal static IEnumerable<string> ModSwaps(string world, string next)
    {
        var live = Disk.Child(world, ModRoot);
        var staged = Disk.Child(next, ModRoot);
        if (!Directory.Exists(live))
        {
            if (Directory.Exists(staged)) yield return ModRoot;
            yield break;
        }
        foreach (var name in ModFolders(live).Union(ModFolders(staged), CI))
            yield return ModRoot + "/" + name;
        foreach (var name in ControlFiles)
            if (File.Exists(Combine(live, name))) yield return ModRoot + "/" + name;
    }
}

internal sealed class ServerModInspection(PackageFiles packages)
{
    private static IEnumerable<string> DisabledIds(string folder)
    {
        foreach (var name in ControlFiles)
        {
            var path = Combine(folder,name);
            Disk.NoLinks(path);
            if (!File.Exists(path)) continue;
            Require(new FileInfo(path).Length <= 1 << 20, "MOD 停用记录过大，请检查后台设置。");
            foreach (var line in File.ReadLines(path))
            {
                var id = line.Trim();
                if (id.Length > 0 && !id.StartsWith('#')) yield return id;
            }
        }
    }

    private Dictionary<string,Slot> ServerSlots(World w) => w.Setup.Mods.Where(s => s.Enabled &&
        packages.Get(s.PackageId).Mod!.Server).ToDictionary(s => packages.Get(s.PackageId).Mod!.Id, CI);

    internal bool HasDrift(World world, string root)
    {
        var folder = Disk.Child(root, ModRoot);
        try
        {
            return DisabledIds(folder).Any() || !ServerSlots(world).Keys.ToHashSet(CI).SetEquals(ModFolders(folder));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or HubError) { return true; }
    }

    internal ModReview Inspect(World w, string worldRoot, Work work)
    {
        var folder = Disk.Child(worldRoot, ModRoot);
        var selected = ServerSlots(w);
        var dirs = ModFolders(folder).Order(CI).ToArray();
        var disabled = DisabledIds(folder).Distinct(CI).Order(CI).ToArray();
        var missing = selected.Keys.Except(dirs, CI).ToArray();
        var extra = dirs.Except(selected.Keys, CI).ToArray();
        var changed = new List<string>();
        var inventory = new List<FileRecord>();
        foreach (var name in dirs)
        {
            var root = Disk.Child(folder,name);
            var entries = Disk.Files(root).Select(file =>
                Disk.Transfer(file, null, Disk.Rel(root,file), work, "核对后台 MOD")).ToList();
            inventory.Add(new(name,0,Disk.Digest(entries)));
            if (!selected.TryGetValue(name,out var slot)) continue;
            var p = packages.Get(slot.PackageId);
            try
            {
                var verified = packages.ValidateManifest(p, slot, root);
                var originals = packages.ModEntries(p, verified);
                if (Disk.Digest(entries.Where(f => f.Path != "mod.json")) !=
                    Disk.Digest(originals.Where(f => f.Path != "mod.json"))) changed.Add(name);
            }
            catch (Exception e) when (e is HubError or JsonException or IOException) { changed.Add(name); }
        }
        var affected = disabled.Concat(missing).ToHashSet(CI);
        var cascade = new List<string>();
        for (bool more = true; more;)
        {
            more = false;
            foreach (var slot in w.Setup.Mods.Where(s => s.Enabled))
            {
                var mod = packages.Get(slot.PackageId).Mod!;
                if (!mod.Dependencies.Any(affected.Contains) || !affected.Add(mod.Id)) continue;
                cascade.Add(mod.Id);
                more = true;
            }
        }
        inventory.Add(new("controls", 0, JsonSerializer.Serialize(new { disabled, w.Setup }, Disk.Json)));
        return new(Disk.Digest(inventory), disabled, missing, extra, [..changed], [..cascade]);
    }
}

public sealed partial class Vault
{
    public bool HasModDrift(World world) =>
        State.Package(world.Setup.ServerId).Kind == "enhanced" &&
        new ServerModInspection(PackagesForInspection()).HasDrift(world, WorldPath(world.Id));

    public ModReview ReviewMods(string id, Work work)
    {
        var w = State.World(id);
        EnsureOffline(id);
        return new ServerModInspection(PackagesForInspection()).Inspect(w, WorldPath(id), work);
    }

    public object ReconcileMods(string id, string stamp, string action, string key, Work work)
    {
        var world = State.World(id);
        var review = ReviewMods(id,work);
        Require(review.HasChanges && stamp == review.Stamp, "后台 MOD 已变化，请重新核对。");
        if (action == "collect")
        {
            Require(review.External.Concat(review.Changed).Contains(key), "请先核对后台 MOD。");
            return ImportMod(Disk.Child(WorldPath(id), ModRoot + "/" + key), work);
        }
        Require(action is "restore" or "sync", "请先核对后台 MOD。");
        var setup = world.Setup;
        if (action == "sync")
        {
            var affected = review.Disabled.Concat(review.Missing).Concat(review.Cascade).ToHashSet(CI);
            Require(review.Changed.Length + review.External.Length == 0 && affected.Count > 0,
                "请先核对后台 MOD。");
            setup = setup with { Mods = setup.Mods.Select(slot =>
                affected.Contains(State.Package(slot.PackageId).Mod!.Id) ? slot with { Enabled=false } : slot).ToList() };
        }
        return ApplySetup(id, setup, work, action == "sync" ? "同步后台停用项" : "恢复 Hub 的 MOD 搭配", review);
    }
}
