using static Rf4Hub.Vault;

namespace Rf4Hub;

// Execute exactly the reviewed steps. Installation callbacks own package registration.
// Read the current catalog after each await, including newly registered stock packages.
internal sealed class InstallRunner(
    Func<BuildCatalog> catalog, Func<string, Package> package,
    Func<InstallStep, Work, Task<Package>> installClient,
    Func<string, string?, Work, Task<Package>> buildClient,
    Func<string, Work, Package> importFramework,
    Func<ServerSource, Work, Task<Package>> installServer,
    Func<string, BuildRevision, Work, Task<Package>> buildEnhanced,
    Func<InstallStep, Work, Task<Package>> installMod)
{
    internal async Task<Setup> Run(ChangeSet plan, string version, Work work)
    {
        var ids = new Dictionary<string, string>();
        foreach (var step in plan.Steps ?? [])
        {
            work.Token.ThrowIfCancellationRequested();
            if (step.Revision is {} locked) catalog().CheckLock(locked);
            if (step.Key == "tool") continue;
            work.Report("准备 " + step.Label);
            var item = step.Key switch
            {
                ClientIntent => await Client(step, version, work),
                ServerIntent => await Enhanced(step, ids, work),
                _ when step.Key.StartsWith(StockIntent, StringComparison.Ordinal) => await Stock(step, version, work),
                _ => await installMod(step, work)
            };
            ids.Add(step.Key, item.Id);
        }
        var result = SetupPlanner.ResolveInstalled(plan, ids);
        work.Token.ThrowIfCancellationRequested();
        return result;
    }

    private static Work BuildWork(InstallStep step, Work work) =>
        step.BuildOnline || step.Bytes > 0 ? work : work.LocalOnly();

    private async Task<Package> Client(InstallStep step, string version, Work work)
    {
        if (step.Revision?.Release != null) return await installClient(step, work);
        if (step.Revision is {} client) return await buildClient(client.Commit, step.Source, BuildWork(step, work));
        return catalog().InstalledClient(version) ?? importFramework(step.Source, work);
    }

    private async Task<Package> Enhanced(InstallStep step, IReadOnlyDictionary<string, string> ids, Work work)
    {
        var server = step.Revision ?? throw new HubError("请重新预览。");
        var tag = step.ResourceTag ?? server.Stock;
        if (step.PackageId != null)
        {
            var item = package(step.PackageId);
            Require(item.Digest == step.Digest && catalog().Built("enhanced", server, tag)?.Id == item.Id, Contracts.Error);
            return item;
        }
        Require(ids.TryGetValue(StockIntent + tag, out var id), Contracts.Error);
        return await buildEnhanced(id, server, BuildWork(step, work));
    }

    private async Task<Package> Stock(InstallStep step, string version, Work work)
    {
        var item = step.PackageId != null ? package(step.PackageId) :
            await installServer(step.Stock ?? throw new HubError("请重新预览。"), work);
        Require(item.Kind == "server" && item.Version == step.Key[StockIntent.Length..] && item.GameVersion == version &&
            (step.Digest == null || item.Digest == step.Digest), "服务版本已变化，请重新检查。");
        return item;
    }
}
