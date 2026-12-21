using System.Reflection;
using System.Text.RegularExpressions;
namespace Rf4Hub;

public sealed record BuildRevision(string Commit, string Date, string Title, string Stock, string Simulator,
    string Game, string Api, string Go, OfcmRelease? Release = null, CompatibilityRange? Compatibility = null,
    HostContract? Host = null)
{
    public string ServerVersion => Stock + "+" + Simulator[..7];
}

public sealed partial class Vault
{
    private const string OfcmRepo = "https://api.github.com/repos/OpenFisherCommunity/OFCM/";
    internal static readonly BuildRevision Fallback = SourceBaseline();
    private static BuildRevision SourceBaseline()
    {
        var metadata = typeof(Vault).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>();
        string Read(string key) => metadata.Single(a => a.Key == key).Value ?? "";
        var commit = Read("OfcmCommit");
        var simulator = Read("SimulatorCommit");
        var api = Read("OfcmApi");
        using var input = typeof(Vault).Assembly.GetManifestResourceStream("OfcmBaseline.contracts.json")
            ?? throw new HubError(Contracts.Error);
        using var snapshot = JsonDocument.Parse(input, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 12 });
        var contracts = snapshot.RootElement;
        var source = new BuildRevision(commit, "", commit[..8], EnhancedSourceVersion,
            simulator, GameVersion, api, "1.27.3",
            Compatibility: Contracts.Requirements(contracts.GetProperty("ofcm"), GameVersion, api),
            Host: Contracts.Host(contracts.GetProperty("rf4ss"), simulator));
        Require(Supported(source), "内置增强版的源码版本信息无效。");
        return source;
    }
    internal static bool HashId(string? value) => value is { Length: 40 } && Regex.IsMatch(value, "^[0-9a-f]{40}$");
    internal static bool Supported(BuildRevision r) => HashId(r.Commit) && HashId(r.Simulator) && r.Game == GameVersion &&
        (r.Release == null || r.Release.Matches(r.Commit)) &&
        SupportedApi(r.Api) && r.Stock != null && Regex.IsMatch(r.Stock, @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") &&
        (r.Release?.Server == null ? r.Go == "1.27.3" : r.Go is { Length: <= 24 } &&
            Regex.IsMatch(r.Go, @"\A[0-9]+\.[0-9]+\.[0-9]+\z") && r.Host?.Resources is { Valid:true }) &&
        (r.Compatibility == null ? r.Host == null && r.Release?.Server == null :
            r.Host?.Commit == r.Simulator && r.Game == r.Compatibility.GameVersion && r.Compatibility.Matches(r.Host));

    internal static BuildRevision PublishedRevision(string commit, string date, string title, OfcmRelease release, JsonElement data)
    {
        var game = data.GetProperty("gameVersion").GetString()!;
        var api = data.GetProperty("apiVersion").GetString()!;
        var upstream = data.GetProperty("upstream");
        var host = Contracts.Host(upstream);
        var revision = new BuildRevision(commit, date, title, data.GetProperty("stock").GetString()!, host.Commit,
            game, api, data.GetProperty("goVersion").GetString()!, release, Contracts.Requirements(data, game, api), host);
        Require(release.Server != null && data.GetProperty("commit").GetString() == commit &&
            data.GetProperty("platform").GetString() == "win-x64" && Supported(revision) &&
            upstream.GetProperty("version").GetString() == revision.ServerVersion, Contracts.Error);
        CheckServerInventory(data);
        return revision;
    }

    internal static BuildRevision InspectRevision(string commit, string date, string title, JsonElement data, string api,
        JsonElement? compatibility = null, HostContract? host = null)
    {
        var match = Regex.Match(api, """const\s+string\s+CurrentVersion\s*=\s*"([0-9.]+)" """.TrimEnd());
        return InspectLock(commit,date,title,data,match.Groups[1].Value, compatibility, host);
    }
    internal static BuildRevision InspectLock(string commit, string date, string title, JsonElement data, string api,
        JsonElement? compatibility = null, HostContract? host = null)
    {
        string Field(string name) => data.GetProperty(name).GetString() ?? "";
        Require(Field("repository") == "https://github.com/OpenFisherCommunity/rf4_server_simulator" &&
            Field("patch") == "patches/core.patch" && Field("files") == "files", "不支持此增强版本的上游布局。");
        var range = compatibility is {} manifest ? Contracts.Requirements(manifest, Field("gameClientVersion"), api) : null;
        var revision = new BuildRevision(commit, date, title, Field("stableRelease"), Field("commit"),
            Field("gameClientVersion"), api, Field("goVersion"), Compatibility: range, Host: host);
        Require(Supported(revision), "增强版本与当前游戏、接口或编译工具不匹配。");
        return revision;
    }
    internal static void ValidateSource(string dir, BuildRevision r)
    {
        var compatibilityPath = Combine(dir, "server/overlay/compatibility.json");
        var compatibility = File.Exists(compatibilityPath) ? Disk.Read<JsonElement>(compatibilityPath, 65536) : (JsonElement?)null;
        var actual = InspectRevision(r.Commit, r.Date, r.Title,
            Disk.Read<JsonElement>(Combine(dir, "server/overlay/upstream.lock.json"), 65536),
            File.ReadAllText(Combine(dir, "client/src/Rf4.Ofcm.Api/OfcmApi.cs")), compatibility, r.Host);
        Require(actual == r, "源码与预览版本不符，请重新检查。");
    }
    internal static void ValidateSourceHost(string dir, BuildRevision r)
    {
        if (r.Compatibility == null) return;
        var path = Combine(dir, "internal/buildinfo/host.json");
        Require(File.Exists(path) && Contracts.Host(Disk.Read<JsonElement>(path, 65536), r.Simulator) == r.Host,
            "源码与预览版本不符，请重新检查。");
    }
    private BuildCatalog BuildIndex => new(State.Packages, State.Releases, State.Revisions,
        State.OfcmChecked == null, BundleRevision?.Release?.Tag, BundleServer?.Tag);

    public IEnumerable<BuildRevision> Builds() => BuildIndex.Builds();
    // Before the first lookup the old bundled preview is useful only for existing
    // libraries. Also refresh pre-contract caches created by older Hub versions.
    internal bool NeedsCatalog => BundleRevision == null && (State.OfcmChecked == null ||
        State.Revisions.Any(r => r.Release is { Server:not null, Archived:false } && r.Host == null) ||
        (!Builds().Any(r => r.Release is { Preview:false } || r.Release is { Archived:false, Server:not null }) &&
            State.Revisions.Any(r => r.Release is { Preview:true, Archived:false })));
    internal Package? Built(string kind, BuildRevision r, string? tag = null) => BuildIndex.Built(kind, r, tag);
    private BuildRevision Revision(string sha) => BuildIndex.Revision(sha);

    // Read only metadata, before preview. A commit from a theme never becomes a URL or git argument.
    private static readonly HttpClient Discovery = new(new HttpClientHandler { AllowAutoRedirect=true, MaxAutomaticRedirections=5, UseCookies=false })
        { MaxResponseContentBufferSize = 1 << 20 };
    internal HttpClient RevisionFeed { get; init; } = Discovery;
    public async Task<int> Discover(Work work, int page = 1, bool first = false, bool sources = false)
    {
        work.RequireInternet();
        Require(page is >= 1 and <= 50, "版本页码无效。");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
        cancel.CancelAfter(TimeSpan.FromSeconds(first ? 10 : 45));
        var preferMirror = !string.IsNullOrWhiteSpace(State.Preferences.UpdateMirror);
        async Task<string?> Read(string path, string api = OfcmRepo, bool json = true)
        {
            Exception? last = null;
            foreach (var url in GitHubSource.ApiUrls(State.Preferences.UpdateMirror, api + path, preferMirror))
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
                attempt.CancelAfter(TimeSpan.FromSeconds(first && preferMirror ? 4 : 12));
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    request.Headers.UserAgent.ParseAdd("RF4-Hub");
                    request.Headers.Accept.ParseAdd("application/vnd.github.raw+json");
                    using var response = await RevisionFeed.SendAsync(request, attempt.Token);
                    if (response.StatusCode == System.Net.HttpStatusCode.NotFound) continue;
                    response.EnsureSuccessStatusCode();
                    var text = await response.Content.ReadAsStringAsync(attempt.Token);
                    if (json) using (JsonDocument.Parse(text)) { }
                    preferMirror = url != api + path;
                    return text;
                }
                catch (Exception e) when (!cancel.IsCancellationRequested &&
                    e is HttpRequestException or TaskCanceledException or IOException or JsonException)
                {
                    last = e;
                }
            }
            if (last != null) throw last;
            return null;
        }
        work.Report("检查增强版本");
        using var doc = JsonDocument.Parse(await Read((sources ? "commits" : "releases")+"?per_page=8&page="+page) ?? throw new HubError("找不到增强版本目录。"));
        List<BuildRevision> found = [];
        var prior=Builds().ToArray();
        foreach (var c in doc.RootElement.EnumerateArray().Take(8))
        {
            BuildRevision? next;
            string sha, date, title;
            OfcmRelease? release = null;
            if (sources)
            {
                if (!c.TryGetProperty("sha", out var source) || source.ValueKind != JsonValueKind.String) continue;
                sha = source.GetString()!;
                if (!HashId(sha) || prior.Any(x => x.Commit == sha && x.Release != null) ||
                    State.Revisions.Any(x => x.Commit == sha && x.Release?.Server != null)) continue;
            }
            else
            {
                if (c.GetProperty("draft").GetBoolean() ||
                    c.GetProperty("tag_name").GetString()?.StartsWith("interop-", StringComparison.Ordinal) == true) continue;
                release = OfcmRelease.Parse(c, out sha);
                bool contract = c.GetProperty("assets").EnumerateArray().Any(a =>
                    a.GetProperty("name").GetString() is {} name && (CI.Equals(name, OfcmRelease.Contract) ||
                        CI.Equals(name, OfcmRelease.ServerBinary) || CI.Equals(name, OfcmRelease.InteropName)));
                // Do not replace or retire a previously known binary when its asset list is damaged.
                var tag = c.GetProperty("tag_name").GetString();
                var original = State.Revisions.Concat(prior).FirstOrDefault(x => x.Release?.Tag == tag && x.Release != null);
                var old = original?.Release;
                Require(!contract || release != null, Contracts.Error);
                if (old != null)
                    Require(original!.Commit == sha && release != null && old.Client == release.Client && old.Overlay == release.Overlay &&
                        old.Server == release.Server && old.Manifest == release.Manifest &&
                        (old.Interop == null || old.Interop == release.Interop),
                        "增强包摘要不符，请重新检查版本。");
                if (release == null) continue;
            }
            try
            {
                if (sources)
                {
                    var meta = c.GetProperty("commit");
                    date = meta.GetProperty("committer").GetProperty("date").GetDateTimeOffset().ToString("O");
                    title = string.Concat((meta.GetProperty("message").GetString() ?? "").Split('\n')[0].Take(96));
                }
                else
                {
                    date = c.GetProperty("published_at").GetDateTimeOffset().ToString("O");
                    title = release!.Tag;
                }
                work.Report("检查增强版本",found.Count,8,sha[..8]);
                var known = prior.Concat(State.Revisions.Where(Supported)).FirstOrDefault(x =>
                    x.Commit == sha && x.Release?.Tag == release?.Tag);
                if (release?.Manifest is {} asset)
                {
                    if (known?.Release?.Manifest == asset && known.Host != null && known.Compatibility != null)
                        next = known with { Date=date, Title=title, Release=release };
                    else
                    {
                        using var data = await Contracts.Download(RevisionFeed, OfcmRepo, asset, cancel.Token,
                            State.Preferences.UpdateMirror, preferMirror);
                        var manifest = data.RootElement;
                        // A future game, platform or OFCM API may coexist with compatible releases.
                        // Unsupported versions are not permission to install a legacy source build.
                        if (manifest.GetProperty("gameVersion").GetString() != GameVersion ||
                            manifest.GetProperty("platform").GetString() != "win-x64" ||
                            !SupportedApi(manifest.GetProperty("apiVersion").GetString())) continue;
                        next = PublishedRevision(sha, date, title, release, manifest);
                    }
                }
                else if (known != null && (sources || known.Release != null))
                    next = known with { Date=date, Title=title, Release=release };
                else
                {
                    // Only pre-contract releases use a legacy source lock. A broken new
                    // distribution is never silently converted to a local build.
                    var json = await Read("contents/server/overlay/upstream.lock.json?ref=" + sha);
                    if (json == null) continue;
                    using var data = JsonDocument.Parse(json);
                    var compatibility = await Read("contents/server/overlay/compatibility.json?ref=" + sha);
                    if (compatibility != null && release != null) throw new HubError(Contracts.Error);
                    using var compatDoc = compatibility == null ? null : Contracts.Parse(Encoding.UTF8.GetBytes(compatibility));
                    HostContract? host = null;
                    if (compatDoc != null)
                    {
                        var simulator = data.RootElement.GetProperty("commit").GetString()!;
                        Require(HashId(simulator), Contracts.Error);
                        var raw = await Read("contents/internal/buildinfo/host.json?ref=" + simulator, Api + "/");
                        Require(raw != null, Contracts.Error);
                        using var contract = Contracts.Parse(Encoding.UTF8.GetBytes(raw));
                        host = Contracts.Host(contract.RootElement, simulator);
                    }
                    var api = await Read("contents/client/src/Rf4.Ofcm.Api/OfcmApi.cs?ref=" + sha, json: false);
                    next = InspectRevision(sha, date, title, data.RootElement, api ?? "", compatDoc?.RootElement, host)
                        with { Release=release };
                    Require(Supported(next), Contracts.Error);
                }
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or HubError)
            {
                if (release?.Manifest != null) throw new HubError(Contracts.Error);
                continue;
            }
            found.Add(next);
        }
        work.Token.ThrowIfCancellationRequested();
        // A newer automatic preview can remove its predecessor. Keep the old identity for existing libraries.
        var keep=State.Revisions.Where(Supported).ToList();
        if (page==1 && !sources)
        {
            if (State.OfcmChecked == null && !keep.Any(r=>r.Commit==PreviewBaseline.Commit && r.Release!=null))
                keep.Insert(0, PreviewBaseline);
            if (doc.RootElement.GetArrayLength()<8 || found.Any(x=>x.Release?.Preview==true))
                keep=keep.Select(r=>r.Release is {Preview:true} preview && preview.Tag != BundleRevision?.Release?.Tag ?
                    r with {Release=preview with {Archived=true}} : r).ToList();
            State.OfcmChecked = Now();
        }
        if (page == 1 && sources) State.RevisionsChecked = Now();
        // A tag can promote the same OFCM commit with a different tested RF4SS
        // build. Preserve old receipts for existing worlds, prefer stable in Builds().
        var merged=found.Concat(keep).DistinctBy(r=>(r.Commit,r.Release?.Tag)).ToList();
        State.Revisions.Clear();
        State.Revisions.AddRange(merged);
        Commit();
        return found.Count;
    }
    public async Task<Package> PrepareServer(string sha, Work work)
    {
        var r = Revision(sha);
        if (Built("enhanced",r) is {} cached) return cached;
        var tag = BuildIndex.ResourceTag(r, null);
        var stock = BuildIndex.FindStock(r, tag) ?? await InstallServer(CheckServer(State.Releases.Single(x => x.Tag == tag), work), work);
        return await BuildEnhanced(stock.Id, null, work, r);
    }
}
