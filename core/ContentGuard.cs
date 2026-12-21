using static Rf4Hub.ItemBindings;

namespace Rf4Hub;

public sealed partial class Vault
{
    // An origin records the immutable definition of a GUID. It can outlive a
    // discarded item. A live inventory entry, mount or ownership reference cannot.
    private static HashSet<string> LiveContent(SaveDatabase db, HashSet<string> tables)
    {
        var queries = new List<string>();
        if (tables.Contains("ofcm_item_origin"))
        {
            var refs = new List<string>();
            foreach (var table in new[] { "item", "owned_items", "container_slot", "rig_component", "rig" })
                if (tables.Contains(table))
                    refs.Add("SELECT guid FROM " + table);
            Require(refs.Count > 0 && tables.Contains("item"), "无法核对 MOD 装备归属，请先检查存档。");
            queries.Add("SELECT o.item_id FROM ofcm_item_origin o JOIN (" +
                string.Join(" UNION ALL ", refs) + ") r ON o.guid=r.guid");
        }
        if (tables.Contains("ofcm_item_definition"))
            foreach (var table in new[] { "item", "owned_items" })
                if (tables.Contains(table))
                    queries.Add("SELECT d.item_id FROM ofcm_item_definition d JOIN " + table + " USING(item_id)");
        if (tables.Contains("ofcm_player_item_numeric"))
            queries.Add("SELECT n.item_id FROM item i JOIN ofcm_player_item_numeric n ON i.uid=n.userid AND i.numeric_id=n.numeric_id");
        return queries.Count == 0 ? new(CI) :
            db.Rows("SELECT DISTINCT item_id FROM (" + string.Join(" UNION ALL ", queries) + ")").ToHashSet(CI);
    }

    private static bool ItemProvider(ModInfo mod) =>
        mod.Capabilities.Any(c => c is "content.items" or "content.gears") ||
        mod.EntryFiles.Any(p => p.EndsWith(".json", StringComparison.OrdinalIgnoreCase));

    internal string[] Retiring(Setup before, Setup after, Func<string,Package> lookup)
    {
        var next = after.Mods.Where(m => m.Enabled).Select(m => lookup(m.PackageId)).ToArray();
        var same = next.Select(p => p.Digest).ToHashSet();
        var original = before.Mods.Where(m => m.Enabled).Select(m => State.Package(m.PackageId)).ToArray();
        bool Retired(Package p)
        {
            if (same.Contains(p.Digest)) return false;
            if (p.Mod?.ContentProvider is not { } provider ||
                !original.Any(x => x.Mod?.Id == provider && same.Contains(x.Digest))) return true;
            var update = next.SingleOrDefault(x => x.Mod?.Id == p.Mod.Id);
            return update == null || !PreservesEquipment(p, update);
        }
        return original.Where(Retired).Select(p => p.Mod!.Id).ToArray();
    }

    private void CheckRetirement(string id, Setup after, Func<string,Package> lookup, Work work)
    {
        var world = State.World(id);
        var before = world.Setup;
        var removed = Retiring(before, after, lookup);
        if (removed.Length == 0 || !HasSave(id)) return;
        var root = WorldPath(id);
        var manifest = WorldBindings(root, before);
        var mods = before.Mods.Where(m => m.Enabled).Select(m => State.Package(m.PackageId).Mod!).ToArray();
        var providers = mods.Any(m => ItemProvider(m) && removed.Contains(m.Id, CI));
        if (!File.Exists(manifest) && !providers) return;
        using var stage = new Stage(this);
        var input = Combine(stage.Path, "progress");
        CopyProgress(id, input, work);
        CheckContentOwners(input, mods, removed, providers);
    }

    private static void CheckContentOwners(string input, ModInfo[] mods, string[] removed, bool providers)
    {
        var file = Combine(input, ReservedBindings);
        var bindings = File.Exists(file) ? ReadBindings(file) : [];
        using var db = new SaveDatabase(Combine(input, MainDb));
        var live = LiveContent(db, db.Tables());
        foreach (var binding in bindings)
        {
            if (!live.Contains(binding.SystemId)) continue;
            var owner = mods.Where(m => binding.ContentId.StartsWith(m.Id + ".", StringComparison.Ordinal))
                .MaxBy(m => m.Id.Length);
            if (owner == null) continue;
            Require(!removed.Contains(owner.Id, CI),
                owner.Name + " 的装备仍在存档中。请先在原环境卸下并处理这些物品，或保留原环境另建新档。");
            live.Remove(binding.SystemId);
        }
        Require(!providers || live.Count == 0, "存档仍有无法核对来源的 MOD 装备，请保留当前搭配并从匹配的备份恢复。");
    }
}
