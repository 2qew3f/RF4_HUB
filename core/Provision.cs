namespace Rf4Hub;

public record InstallStep(string Key, string Label, string Action, long Bytes = 0, string Source = "",
    Vault.ModAsset? Asset = null, BuildRevision? Revision = null, string? PackageId = null, string? Digest = null,
    ServerSource? Stock = null, bool BuildOnline = false, string? ResourceTag = null, ClientTransfer? Client = null);
public sealed record ClientTransfer(long PlayerBytes, long InteropBytes, bool PublishedInterop, string? LocalDigest);
public sealed partial class Vault
{
    // Temporary selection keys are valid only in the planner. The persisted
    // setup, including queued work, always references verified package ids.
    public const string ClientIntent = "@client";
    public const string ServerIntent = "@enhanced";
    public const string StockIntent = "@stock:";
    public const string ModIntent = "@mod:";
    private ClientRuntimeSources Runtimes => new(Root, State.Packages, State.Externals, State.Bases, PackagePath);
    public string OfflineClient => Runtimes.OfflineClient;

    // A stock tag can have several builds. Reuse only the pinned simulator + overlay pair.
    internal static bool PinnedBuild(Package p) =>
        p.Kind == "enhanced" && p.Version == EnhancedBuild && p.Source == FrameworkPin;
    internal Package? InstalledEnhanced(string version) =>
        State.Packages.Find(p => p.GameVersion == version && PinnedBuild(p));

    public bool HasLocalClient() => Runtimes.Select(null, build:true,playerOnly:true).Length != 0;
    public Package PrepareClient(Work work) => ImportFramework(Runtimes.Select(null), work);

    public static bool NeedsPreparation(Setup s) => s.ServerId.StartsWith('@') ||
        s.FrameworkId.StartsWith('@') || s.Mods.Any(m => m.PackageId.StartsWith('@'));

    private async Task<Package> InspectMod(CommunityMod entry, ModAsset asset, string key, Work work)
    {
        var path = await ModArchive(entry, asset, work.LocalOnly());
        return ReadPackage(path, work, entry, key);
    }

    public async Task<ChangeSet> PreviewInstall(Setup s, string? existing, string? source, Work work)
    {
        Require(s.Mods.Count <= 200 && s.Mods.Count(m => m.PackageId.StartsWith(ModIntent, StringComparison.Ordinal)) <= 24,
            "请分批添加社区 MOD，每次最多 24 个。");
        var version = State.Base(s.BaseId).Version;
        work = work.LocalOnly();
        var preview = new InstallPreview(version, BuildIndex, Runtimes, LocalServers, new BuildTools(Root), Assets, work);
        (Setup Setup, List<string> Added, List<string> Failures) resolved;
        try
        {
            resolved = await ModDependencies.Resolve(s, version, State.Package, State.Packages, State.Community,
                key => preview.Mod(key, Listed, CachedMod, InspectMod), work.Token);
        }
        catch (InstallPreview.MissingManifest pending)
        {
            return new(s, [], [], [], ["需要先取得 MOD 包才能检查前置。"], 0, 0, false, [], MissingMod:pending.Id);
        }
        preview.Failures.AddRange(resolved.Failures);
        var planner = Planner(preview.Packages);
        var needsWater = resolved.Setup.Mods.Where(slot => slot.Enabled)
            .Any(slot => planner.Lookup(slot.PackageId).Mod?.ApiVersion == WaterApi);
        s = preview.Select(resolved.Setup, source, needsWater);
        var plan = planner.Plan(s, existing);
        plan.Blocks.AddRange(preview.Failures);
        if (!string.IsNullOrEmpty(existing) && plan.Blocks.Count == 0)
        {
            try { CheckRetirement(existing, s, planner.Lookup, work); }
            catch (HubError e) { plan.Blocks.Add(e.Message); }
        }
        return SetupPlanner.WithInstallation(plan, preview.Steps, resolved.Added);
    }

    public async Task<Setup> Provision(ChangeSet plan, string? existing, Work work)
    {
        Require(plan.Blocks.Count == 0, "请先解决预览中的问题。");
        if (plan.RequiresNetwork) work.RequireInternet();
        else work = work.LocalOnly();
        Disk.Space(Root, plan.Temporary);
        var runner = new InstallRunner(() => BuildIndex, id => State.Package(id), InstallClient, BuildClient,
            ImportFramework, InstallServer, (id, revision, task) => BuildEnhanced(id, null, task, revision), InstallMod);
        var result = await runner.Run(plan, State.Base(plan.Proposed.BaseId).Version, work);
        CheckPlan(result, existing);
        return result;
    }

    private async Task<Package> InstallMod(InstallStep step, Work work)
    {
        Package item;
        var entry = Listed(step.Key[ModIntent.Length..]);
        if (step.PackageId is {} pinned)
            item = State.Package(pinned);
        else
        {
            var asset = step.Asset ?? throw new HubError("请重新预览社区 MOD。");
            Require((asset.BundledCommit != null ? Sample(entry) == asset : entry.Repo == step.Source),
                "请重新预览社区 MOD。");
            item = ImportMod(await ModArchive(entry, asset, work.LocalOnly()), work, entry);
        }
        Require(item.Digest == step.Digest && item.Mod?.Id == entry.Id && item.Version == entry.Version,
            "请重新预览社区 MOD。");
        return item;
    }
}
