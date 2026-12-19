using System.Reflection;
using System.Text.RegularExpressions;
namespace Rf4Hub;

public sealed record CompatibilityRange(string Rf4ssHostApi, string GameVersion, string[] Capabilities)
{
    public bool Matches(string hostApi, string gameVersion, IReadOnlySet<string> hostCapabilities)
    {
        if (GameVersion != gameVersion || hostApi is not { Length: > 0 and <= 6 } ||
            !Regex.IsMatch(hostApi, @"\A[1-9][0-9]{0,5}\z") || Capabilities is not { Length: > 0 and <= 128 } ||
            Capabilities.Any(x => x is not { Length: > 0 and <= 64 } ||
                !Regex.IsMatch(x, @"\A[a-z][a-z0-9-]*\z")) ||
            Capabilities.Distinct(StringComparer.Ordinal).Count() != Capabilities.Length)
            return false;
        var tokens = Rf4ssHostApi.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length is 0 or > 8 || Rf4ssHostApi.Length > 71)
            return false;
        int min = 1, max = 999999;
        foreach (var token in tokens)
        {
            var match = Regex.Match(token, @"\A(>=|<=|>|<|=)?([1-9][0-9]{0,5})\z");
            if (!match.Success) return false;
            var expected = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            switch (match.Groups[1].Value)
            {
                case ">=": min = Math.Max(min, expected); break;
                case ">": min = Math.Max(min, expected + 1); break;
                case "<=": max = Math.Min(max, expected); break;
                case "<": max = Math.Min(max, expected - 1); break;
                default: min = Math.Max(min, expected); max = Math.Min(max, expected); break;
            }
        }
        return min <= max && int.Parse(hostApi, System.Globalization.CultureInfo.InvariantCulture) >= min &&
            int.Parse(hostApi, System.Globalization.CultureInfo.InvariantCulture) <= max &&
            Capabilities.All(hostCapabilities.Contains);
    }
}

public sealed record BuildRevision(string Commit, string Date, string Title, string Stock, string Simulator,
    string Game, string Api, string Go, OfcmRelease? Release = null, CompatibilityRange? Compatibility = null)
{
    public string ServerVersion => Stock + "+" + Simulator[..7];
}

public sealed partial class Vault
{
    private const string OfcmRepo = "https://api.github.com/repos/OpenFisherCommunity/OFCM/";
    internal const string Rf4ssHostApi = "1";
    internal static readonly IReadOnlySet<string> Rf4ssCapabilities = new HashSet<string>(StringComparer.Ordinal)
    {
        "build-info", "request-hooks", "session-events", "server-events", "shared-tunnel-rpc",
        "room-invite-v1", "gateway-admission", "host-lifecycle", "item-catalog"
    };
    internal static readonly BuildRevision Fallback = SourceBaseline();
    private static BuildRevision SourceBaseline()
    {
        var metadata = typeof(Vault).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>();
        string Read(string key) => metadata.Single(a => a.Key == key).Value ?? "";
        var commit = Read("OfcmCommit");
        var source = new BuildRevision(commit, "", commit[..8], EnhancedSourceVersion,
            Read("SimulatorCommit"), GameVersion, Read("OfcmApi"), "1.27.3");
        Require(Supported(source), "内置增强版的源码版本信息无效。");
        return source;
    }
    internal static bool HashId(string? value) => value is { Length: 40 } && Regex.IsMatch(value, "^[0-9a-f]{40}$");
    internal static bool Supported(BuildRevision r) => HashId(r.Commit) && HashId(r.Simulator) && r.Game == GameVersion &&
        (r.Release == null || r.Release.Matches(r.Commit)) &&
        SupportedApi(r.Api) && r.Go == "1.27.3" && Regex.IsMatch(r.Stock, @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") &&
        (r.Compatibility == null || r.Compatibility.Matches(Rf4ssHostApi, r.Game, Rf4ssCapabilities));

    internal static BuildRevision InspectRevision(string commit, string date, string title, JsonElement data, string api,
        JsonElement? compatibility = null)
    {
        var match = Regex.Match(api, """const\s+string\s+CurrentVersion\s*=\s*"([0-9.]+)" """.TrimEnd());
        return InspectLock(commit,date,title,data,match.Groups[1].Value, compatibility);
    }
    private static BuildRevision InspectLock(string commit, string date, string title, JsonElement data, string api,
        JsonElement? compatibility = null)
    {
        string Field(string name) => data.GetProperty(name).GetString() ?? "";
        Require(Field("repository") == "https://github.com/OpenFisherCommunity/rf4_server_simulator" &&
            Field("patch") == "patches/core.patch" && Field("files") == "files", "不支持此增强版本的上游布局。");
        CompatibilityRange? range = null;
        if (compatibility is { } manifest && manifest.ValueKind != JsonValueKind.Undefined)
        {
            string Required(string name) => manifest.GetProperty("requires").GetProperty(name).GetString() ?? "";
            var capabilities = manifest.TryGetProperty("capabilities", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : [];
            Require(manifest.GetProperty("schema").GetInt32() == 1 && manifest.GetProperty("component").GetString() == "ofcm" &&
                manifest.GetProperty("apiVersion").GetString() == api &&
                manifest.GetProperty("gameVersion").GetString() == Field("gameClientVersion") &&
                Required("gameVersion") == Field("gameClientVersion") && capabilities.Length > 0 &&
                capabilities.All(x => x.Length > 0), "OFCM 兼容性清单无效。");
            range = new CompatibilityRange(Required("rf4ssHostApi"), Field("gameClientVersion"), capabilities);
        }
        var revision = new BuildRevision(commit, date, title, Field("stableRelease"), Field("commit"),
            Field("gameClientVersion"), api, Field("goVersion"), Compatibility: range);
        Require(Supported(revision), "增强版本与当前游戏、接口或编译工具不匹配。");
        return revision;
    }
    internal static void ValidateSource(string dir, BuildRevision r)
    {
        var compatibilityPath = Combine(dir, "server/overlay/compatibility.json");
        var compatibility = File.Exists(compatibilityPath) ? Disk.Read<JsonElement>(compatibilityPath, 65536) : (JsonElement?)null;
        var actual = InspectRevision(r.Commit, r.Date, r.Title,
            Disk.Read<JsonElement>(Combine(dir, "server/overlay/upstream.lock.json"), 65536),
            File.ReadAllText(Combine(dir, "client/src/Rf4.Ofcm.Api/OfcmApi.cs")), compatibility);
        // Pre-manifest baselines are allowed to validate a newer source tree.
        // Once a revision was discovered with a manifest, compare the full
        // compatibility range as part of the source identity.
        bool Same(BuildRevision x, BuildRevision y) =>
            x.Commit == y.Commit && x.Date == y.Date && x.Title == y.Title && x.Stock == y.Stock &&
            x.Simulator == y.Simulator && x.Game == y.Game && x.Api == y.Api && x.Go == y.Go &&
            (x.Compatibility == null && y.Compatibility == null ||
             x.Compatibility != null && y.Compatibility != null &&
             x.Compatibility.Rf4ssHostApi == y.Compatibility.Rf4ssHostApi &&
             x.Compatibility.GameVersion == y.Compatibility.GameVersion &&
             x.Compatibility.Capabilities.Order(StringComparer.Ordinal)
                .SequenceEqual(y.Compatibility.Capabilities.Order(StringComparer.Ordinal)));
        Require(Same(actual, r) || (r.Compatibility == null && Same(actual with { Compatibility = null }, r)),
            "源码与预览版本不符，请重新检查。");
    }
    // Older Hub builds cached a moving simulator/API against immutable source and release commits.
    // Correct only known source fields, preserving discovery dates, digests and withdrawn releases.
    private static BuildRevision RepairBaseline(BuildRevision r)
    {
        var baseline = r.Commit == FrameworkPin ? Fallback : r.Commit == PreviewBaseline.Commit ? PreviewBaseline : null;
        return baseline == null ? r : r with { Simulator = baseline.Simulator, Api = baseline.Api };
    }
    public IEnumerable<BuildRevision> Builds() => (State.OfcmChecked == null ? new[] { PreviewBaseline } : Array.Empty<BuildRevision>())
        .Concat(State.Revisions.Where(Supported).Select(RepairBaseline)).Append(Fallback)
        .DistinctBy(r => r.Commit)
        .OrderBy(r => r.Release switch { {Archived:true} => 3, {Preview:false} => 0, {Preview:true} => 1, _ => 2 })
        .ThenByDescending(r=>r.Release is {Preview:false} ? Version.TryParse(r.Release.Tag[1..],out var v) ? v : null : null)
        .ThenByDescending(r=>r.Release!=null ? r.Date : "", StringComparer.Ordinal);
    internal Package? Built(string kind, BuildRevision r) => State.Packages.Find(p => p.Kind == kind &&
        p.GameVersion == r.Game && p.Source == r.Commit && p.Version == (kind == "framework" ? r.Api : r.ServerVersion));
    private BuildRevision Revision(string sha, string? tag = null) =>
        Builds().FirstOrDefault(r => (sha == "" || r.Commit == sha) && (sha!="" || r.Release is not {Archived:true}) && (tag == null || r.Stock == tag))
            ?? throw new HubError("找不到匹配的增强版本，请重新选择。");
    // Read only metadata, before preview. A commit from a theme never becomes a URL or git argument.
    private static readonly HttpClient Discovery = new(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false })
        { MaxResponseContentBufferSize = 1 << 20 };
    internal HttpClient RevisionFeed { get; init; } = Discovery;
    public async Task<int> Discover(Work work, int page = 1, bool first = false, bool sources = false)
    {
        work.RequireInternet();
        Require(page is >= 1 and <= 50, "版本页码无效。");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
        cancel.CancelAfter(TimeSpan.FromSeconds(first ? 10 : 45));
        async Task<string> Read(string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, OfcmRepo + path);
            request.Headers.UserAgent.ParseAdd("RF4-Hub");
            request.Headers.Accept.ParseAdd("application/vnd.github.raw+json");
            using var response = await RevisionFeed.SendAsync(request, cancel.Token);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return "";
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(cancel.Token);
        }
        work.Report("检查增强版本");
        using var doc = JsonDocument.Parse(await Read((sources ? "commits" : "releases")+"?per_page=8&page="+page));
        List<BuildRevision> found = [];
        var prior=Builds().ToArray();
        foreach (var c in doc.RootElement.EnumerateArray().Take(8))
        {
            BuildRevision? next;
            try
            {
                string sha, date, title;
                OfcmRelease? release=null;
                if (sources)
                {
                    sha=c.GetProperty("sha").GetString()!;
                    if (!HashId(sha) || prior.Any(x=>x.Commit==sha && x.Release!=null)) continue;
                    var meta=c.GetProperty("commit");
                    date=meta.GetProperty("committer").GetProperty("date").GetDateTimeOffset().ToString("O");
                    title=string.Concat((meta.GetProperty("message").GetString() ?? "").Split('\n')[0].Take(96));
                }
                else
                {
                    release=OfcmRelease.Parse(c,out sha);
                    if (release==null) continue;
                    date=c.GetProperty("published_at").GetDateTimeOffset().ToString("O");
                    title=release.Tag;
                }
                work.Report("检查增强版本",found.Count,8,sha[..8]);
                var known=prior.FirstOrDefault(x=>x.Commit==sha);
                if (known!=null)
                {
                    // Source browsing cannot withdraw a release, replace its digests,
                    // or make an archived preview selectable as an unverified build.
                    next=sources && known.Release!=null ? known : known with {Date=date,Title=title,Release=release};
                }
                else
                {
                    var json=await Read("contents/server/overlay/upstream.lock.json?ref="+sha);
                    if (json=="") continue;
                    var api=await Read("contents/client/src/Rf4.Ofcm.Api/OfcmApi.cs?ref="+sha);
                    var compatibility=await Read("contents/server/overlay/compatibility.json?ref="+sha);
                    using var data=JsonDocument.Parse(json);
                    using var compatDoc=compatibility == "" ? null : JsonDocument.Parse(compatibility);
                    next=InspectRevision(sha,date,title,data.RootElement,api,compatDoc?.RootElement) with {Release=release};
                }
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or HubError) { continue; }
            if (prior.FirstOrDefault(r=>r.Commit==next.Commit)?.Release is {} old && next.Release is {} update)
                Require(old.Client.Sha256==update.Client.Sha256 && old.Overlay.Sha256==update.Overlay.Sha256,
                    "增强包摘要不符，请重新检查版本。");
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
                keep=keep.Select(r=>r.Release is {Preview:true} preview ?
                    r with {Release=preview with {Archived=true}} : r).ToList();
            State.OfcmChecked = Now();
        }
        if (page == 1 && sources) State.RevisionsChecked = Now();
        var merged=found.OrderBy(x=>x.Release?.Preview).Concat(keep).DistinctBy(r=>r.Commit).ToList();
        State.Revisions.Clear();
        State.Revisions.AddRange(merged);
        Commit();
        return found.Count;
    }
    public async Task<Package> PrepareServer(string sha, Work work)
    {
        var r = Revision(sha);
        if (Built("enhanced",r) is {} cached) return cached;
        var stock = State.Packages.Find(p => p.Kind == "server" && p.GameVersion == r.Game && p.Version == r.Stock)
            ?? await Download(r.Stock, work);
        return await BuildEnhanced(stock.Id, null, work, r);
    }
}
