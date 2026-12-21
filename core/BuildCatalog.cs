namespace Rf4Hub;

// A read-only view for one operation. Refresh and package registration stay in Vault.
internal sealed class BuildCatalog(
    IReadOnlyList<Package> packages,
    IReadOnlyList<ServerRelease> releases,
    IReadOnlyList<BuildRevision> revisions,
    bool firstLookup,
    string? bundledRelease = null,
    string? bundledStock = null)
{
    // Older Hub builds cached a moving simulator/API against immutable source and release commits.
    // Correct only known source fields, preserving discovery dates, digests and withdrawn releases.
    private static BuildRevision RepairBaseline(BuildRevision r)
    {
        if (r.Compatibility != null) return r;
        if (r.Commit == Vault.FrameworkPin && r.Release == null)
            return Vault.Fallback with { Date = r.Date, Title = r.Title };
        return r.Commit == Vault.PreviewBaseline.Commit
            ? r with { Simulator = Vault.PreviewBaseline.Simulator, Api = Vault.PreviewBaseline.Api } : r;
    }
    internal IEnumerable<BuildRevision> Builds() => (firstLookup ? new[] { Vault.PreviewBaseline } : Array.Empty<BuildRevision>())
        .Concat(revisions.Where(Vault.Supported).Select(RepairBaseline)).Append(Vault.Fallback)
        .OrderByDescending(r => bundledRelease != null && r.Release?.Tag == bundledRelease)
        .ThenBy(r => r.Release switch { {Archived:true} => 3, {Preview:false} => 0, {Preview:true} => 1, _ => 2 })
        .ThenByDescending(r=>r.Release is {Preview:false} ? Version.TryParse(r.Release.Tag[1..],out var v) ? v : null : null)
        .ThenByDescending(r=>r.Release!=null ? r.Date : "", StringComparer.Ordinal)
        .DistinctBy(r => r.Commit);

    internal Package? Built(string kind, BuildRevision r, string? tag = null) => packages.FirstOrDefault(p => p.Kind == kind &&
        p.GameVersion == r.Game && p.Source == r.Commit && p.Version == (kind == "framework" ? r.Api : r.ServerVersion) &&
        (r.Release?.Server == null || (kind == "framework" ? p.ClientArchive == r.Release.Client.Sha256 :
            MatchesPair(p, r) && (tag == null || p.Pair?.ResourceTag == tag))));
    internal BuildRevision Revision(string sha, string? tag = null) =>
        Builds().FirstOrDefault(r => (sha == "" || r.Commit == sha) && (sha!="" || r.Release is not {Archived:true}) && (tag == null || ResourceTags(r).Contains(tag)))
            ?? throw new HubError("找不到匹配的增强版本，请重新选择。");

    internal bool Listed(BuildRevision r) => r.Release is { Archived: false } &&
        (!firstLookup || r.Commit != Vault.PreviewBaseline.Commit);

    internal void CheckLock(BuildRevision locked)
    {
        var current = Revision(locked.Commit);
        Require(current with { Date = locked.Date, Title = locked.Title } == locked,
            "增强版本信息已变更，请重新预览。");
    }

    // A manual pin always wins. For floating choices, prefer installed builds,
    // then a complete distribution, then a prebuilt server with matching resources.
    internal BuildRevision Pick(string value, string kind, string? tag, bool paired, bool needsWater, bool manual)
    {
        if (value != "latest") return Revision(value, tag);
        var choices = Builds().Where(r => (!needsWater || r.Api == Vault.WaterApi) &&
            (tag == null || ResourceTags(r).Contains(tag)));
        var local = choices.FirstOrDefault(r => paired
            ? Built("enhanced", r, tag) != null && Built("framework", r) != null
            : Built(kind, r, tag) != null);
        if (local != null) return local;
        if ((kind == "framework" || paired) && !manual &&
            choices.FirstOrDefault(r => r.Release is { Archived: false, Interop: not null } &&
                (!paired || r.Release.Server != null)) is {} complete)
            return complete;
        if ((kind == "enhanced" || paired) &&
            choices.FirstOrDefault(r => r.Release is { Archived: false, Server: not null } &&
                (tag != null || ResourceTags(r).Any())) is {} direct)
            return direct;
        if (needsWater && choices.FirstOrDefault(r => r.Release is { Archived: false }) is {} compatible)
            return compatible;
        return Revision("", tag);
    }

    internal Package? InstalledMod(CommunityMod entry)
    {
        var local = packages.Where(p => p.Mod?.Id == entry.Id && p.Version == entry.Version).Take(2).ToArray();
        Require(local.Length <= 1, entry.Name + " 有多个本地包，请手动选择。");
        return local.FirstOrDefault();
    }

    internal Package? InstalledClient(string version) => packages.Where(p =>
        p.Kind == "framework" && p.GameVersion == version && Vault.SupportedApi(p.Version))
        .OrderByDescending(p => p.Version == Vault.WaterApi).FirstOrDefault();

    internal ServerRelease? Release(string tag, string game) =>
        releases.FirstOrDefault(r => r.Tag == tag && r.GameVersion == game);

    internal Package? Stock(string tag, string game) =>
        packages.FirstOrDefault(p => p.Kind == "server" && p.Version == tag && p.GameVersion == game);

    internal static bool MatchesPair(Package p, BuildRevision r) => p.Kind == "enhanced" && p.GameVersion == r.Game &&
        p.Source == r.Commit && p.Version == r.ServerVersion && p.ServerApi == r.Api && p.Host == r.Host &&
        p.Pair is {} pair && pair.Simulator == r.Simulator && pair.Overlay == r.Commit &&
        pair.ServerSha256 == r.Release?.Server?.Sha256 && pair.ManifestSha256 == r.Release?.Manifest?.Sha256 &&
        (pair.ResourceTag == r.Stock || Vault.ValidServerTag(pair.ResourceTag, Vault.PreviewTag(pair.ResourceTag))) &&
        ServerResources.Digest(pair.ResourceDigest);

    // A pre-contract stable archive may only supply resources for its named baseline.
    // It never proves Host API support. Rehash both resources before installing.
    internal static bool ResourcesMatch(BuildRevision r, string tag, string game, HostContract? host)
    {
        if (game != r.Game) return false;
        if (r.Release?.Server == null) return tag == r.Stock;
        if (host == null) return tag == r.Stock;
        return r.Compatibility?.Matches(host) == true && host.Resources != null && host.Resources == r.Host?.Resources;
    }

    internal Package? FindStock(BuildRevision r, string tag) => packages.FirstOrDefault(p =>
        p.Kind == "server" && p.Version == tag && ResourcesMatch(r, tag, p.GameVersion, p.Host) &&
        (r.Release?.Server == null || p.Host != null || p.Source is "OpenFisherCommunity" or "offline" ||
         p.Source.StartsWith("core:", StringComparison.Ordinal)));

    internal IEnumerable<string> ResourceTags(BuildRevision r)
    {
        if (r.Release?.Server == null) return [r.Stock];
        var installed = packages.Where(p => p.Kind == "server" && p.GameVersion == r.Game)
            .Select(p => p.Version).Where(tag => FindStock(r, tag) != null);
        var available = releases.Where(x => ResourcesMatch(r, x.Tag, x.GameVersion, x.Host)).Select(x => x.Tag);
        var cached = packages.Where(p => MatchesPair(p, r)).Select(p => p.Pair!.ResourceTag);
        return installed.Concat(available).Concat(cached).Distinct(StringComparer.Ordinal);
    }

    internal string ResourceTag(BuildRevision r, string? requested)
    {
        var tags = ResourceTags(r);
        if (!string.IsNullOrEmpty(requested))
        {
            Require(tags.Contains(requested), "找不到匹配的增强版本，请重新选择。");
            return requested;
        }
        return tags.OrderByDescending(tag => r.Release?.Tag == bundledRelease && tag == bundledStock)
            .ThenBy(tag => FindStock(r, tag) == null)
            .ThenBy(tag => Vault.PreviewTag(tag))
            .ThenBy(tag => tag != r.Stock)
            .ThenByDescending(tag => Version.TryParse(tag[1..], out var v) ? v : null)
            .ThenByDescending(tag => tag, StringComparer.Ordinal)
            .FirstOrDefault() ?? throw new HubError("缺少匹配的纯净版服务端，请刷新版本或导入完整包。");
    }
}
