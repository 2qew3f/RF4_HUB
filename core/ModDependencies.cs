namespace Rf4Hub;

internal static class ModDependencies
{
    internal static async Task<(Setup Setup, List<string> Added, List<string> Failures)> Resolve(
        Setup input, string game, Func<string, Package> installed, IReadOnlyList<Package> packages,
        IReadOnlyList<CommunityMod> community, Func<string, Task<ModInfo>> previewMod, CancellationToken token)
    {
        var failures = new List<string>();
        var slots = input.Mods.ToList();
        var chosen = new Dictionary<string, int>(CI);
        var added = new List<string>();
        var processed = new HashSet<string>(CI);
        var queue = new Queue<int>();
        for (int i = 0; i < slots.Count; i++)
        {
            var key = slots[i].PackageId;
            var id = key.StartsWith(Vault.ModIntent, StringComparison.Ordinal) ? key[Vault.ModIntent.Length..] :
                installed(key).Mod?.Id ?? throw new HubError("选中的组件不是 Mod。");
            Require(chosen.TryAdd(id, i), "同一 Mod 只能保留一个版本：" + id);
            queue.Enqueue(i);
        }

        bool client = false, server = false;
        while (queue.TryDequeue(out int index))
        {
            token.ThrowIfCancellationRequested();
            var slot = slots[index];
            var mod = slot.PackageId.StartsWith(Vault.ModIntent, StringComparison.Ordinal)
                ? await previewMod(slot.PackageId) : installed(slot.PackageId).Mod!;
            if (!slot.Enabled || !processed.Add(mod.Id)) continue;
            client |= mod.Client || mod.Required;
            server |= mod.Server;
            foreach (var id in mod.Dependencies)
            {
                if (chosen.TryGetValue(id, out var found))
                {
                    if (slots[found].Enabled) continue;
                    slots[found] = slots[found] with { Enabled = true };
                    added.Add(id);
                    queue.Enqueue(found);
                    continue;
                }
                var matches = packages.Where(p => p.Mod is {} m && m.Id == id &&
                    Vault.SupportedApi(m.ApiVersion) && (m.GameVersion == "*" || m.GameVersion == game) && !m.NativePatch).ToArray();
                if (matches.Length > 1)
                {
                    failures.Add(id + " 有多个本地包，请手动选择。");
                    continue;
                }
                if (matches.Length == 0 && !community.Any(m => m.Id == id && Vault.SupportedApi(m.ApiVersion)))
                    continue; // SetupPlanner reports who needs this missing dependency.
                Require(slots.Count < 200, "方案内的 Mod 数量超过上限。");
                chosen.Add(id, slots.Count);
                added.Add(id);
                queue.Enqueue(slots.Count);
                slots.Add(new(matches.FirstOrDefault()?.Id ?? Vault.ModIntent + id, Automatic:true));
            }
        }
        var result = input with { Mods = slots };
        if (client && !result.HasClient)
            result = result with { FrameworkId = Vault.ClientIntent, ClientRevision = result.ClientRevision is "" ? "latest" : result.ClientRevision };
        if (server && !result.KeepPureServer && (result.ServerId.StartsWith(Vault.StockIntent, StringComparison.Ordinal) ||
            result.ServerId != Vault.ServerIntent && installed(result.ServerId).Kind == "server"))
        {
            var tag = result.ServerId.StartsWith(Vault.StockIntent, StringComparison.Ordinal) ?
                result.ServerId[Vault.StockIntent.Length..] : installed(result.ServerId).Version;
            result = result with { ServerId = Vault.ServerIntent, StockTag = tag, ServerRevision = result.ServerRevision is "" ? "latest" : result.ServerRevision };
        }
        return (result, added, failures);
    }
}
