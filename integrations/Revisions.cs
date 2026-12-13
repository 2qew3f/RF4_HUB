using System.Text.RegularExpressions;
namespace Rf4Hub;

public sealed record BuildRevision(string Commit, string Date, string Title, string Stock, string Simulator,
    string Game, string Api, string Go)
{
    public string ServerVersion => Stock + "+" + Simulator[..7];
}

public sealed partial class Vault
{
    private const string OfcmRepo = "https://api.github.com/repos/OpenFisherCommunity/OFCM/";
    internal static readonly BuildRevision Fallback = new(FrameworkPin, "", "Hub 0.4.2", EnhancedSourceVersion,
        SimulatorPin, GameVersion, OfcmVersion, "1.27.3");
    internal static bool HashId(string? value) => value is { Length: 40 } && Regex.IsMatch(value, "^[0-9a-f]{40}$");
    internal static bool Supported(BuildRevision r) => HashId(r.Commit) && HashId(r.Simulator) && r.Game == GameVersion &&
        r.Api == OfcmVersion && r.Go == "1.27.3" && Regex.IsMatch(r.Stock, @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z");

    internal static BuildRevision InspectRevision(string commit, string date, string title, JsonElement data, string api)
    {
        string Field(string name) => data.GetProperty(name).GetString() ?? "";
        Require(Field("repository") == "https://github.com/OpenFisherCommunity/rf4_server_simulator" &&
            Field("patch") == "patches/core.patch" && Field("files") == "files", "不支持此增强版本的上游布局。");
        var match = Regex.Match(api, """const\s+string\s+CurrentVersion\s*=\s*"([0-9.]+)" """.TrimEnd());
        var revision = new BuildRevision(commit, date, title, Field("stableRelease"), Field("commit"),
            Field("gameClientVersion"), match.Groups[1].Value, Field("goVersion"));
        Require(Supported(revision), "增强版本与当前游戏、接口或编译工具不匹配。");
        return revision;
    }
    internal static void ValidateSource(string dir, BuildRevision r)
    {
        var actual = InspectRevision(r.Commit, r.Date, r.Title,
            Disk.Read<JsonElement>(Combine(dir, "server/overlay/upstream.lock.json"), 65536),
            File.ReadAllText(Combine(dir, "client/src/Rf4.Ofcm.Api/OfcmApi.cs")));
        Require(actual == r, "源码与预览版本不符，请重新检查。");
    }
    public IEnumerable<BuildRevision> Builds() => State.Revisions.Where(Supported).Append(Fallback).DistinctBy(r => r.Commit);
    internal Package? Built(string kind, BuildRevision r) => State.Packages.Find(p => p.Kind == kind &&
        p.GameVersion == r.Game && p.Source == r.Commit && p.Version == (kind == "framework" ? r.Api : r.ServerVersion));
    private BuildRevision Revision(string sha, string? tag = null) =>
        Builds().FirstOrDefault(r => (sha == "" || r.Commit == sha) && (tag == null || r.Stock == tag))
            ?? throw new HubError("找不到匹配的增强版本，请重新选择。");
    // Read only metadata, before preview. A commit from a theme never becomes a URL or git argument.
    private static readonly HttpClient Discovery = new(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false })
        { MaxResponseContentBufferSize = 1 << 20 };
    public async Task<int> Discover(Work work, int page = 1, bool first = false)
    {
        Require(page is >= 1 and <= 50, "版本页码无效。");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
        cancel.CancelAfter(TimeSpan.FromSeconds(first ? 7 : 40));
        async Task<string> Read(string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, OfcmRepo + path);
            request.Headers.UserAgent.ParseAdd("RF4-Hub");
            request.Headers.Accept.ParseAdd("application/vnd.github.raw+json");
            using var response = await Discovery.SendAsync(request, cancel.Token);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return "";
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(cancel.Token);
        }
        work.Report("检查增强版本");
        using var doc = JsonDocument.Parse(await Read("commits?per_page=6&page=" + page));
        List<BuildRevision> found = [];
        foreach (var c in doc.RootElement.EnumerateArray().Take(6))
        {
            var sha = c.GetProperty("sha").GetString()!;
            if (!HashId(sha)) continue;
            var meta = c.GetProperty("commit");
            var date = meta.GetProperty("committer").GetProperty("date").GetDateTimeOffset().ToString("O");
            var title = string.Concat((meta.GetProperty("message").GetString() ?? "").Split('\n')[0].Take(96));
            work.Report("检查增强版本", found.Count, 6, sha[..8]);
            if (Builds().FirstOrDefault(x => x.Commit == sha) is {} known)
                found.Add(known with { Date = date, Title = title });
            else
            {
                var json = await Read("contents/server/overlay/upstream.lock.json?ref=" + sha);
                if (json == "") continue;
                var api = await Read("contents/client/src/Rf4.Ofcm.Api/OfcmApi.cs?ref=" + sha);
                try
                {
                    using var data = JsonDocument.Parse(json);
                    found.Add(InspectRevision(sha,date,title,data.RootElement,api));
                }
                catch (Exception ex) when (ex is HubError or JsonException or KeyNotFoundException or InvalidOperationException) { continue; }
            }
            if (first) break;
        }
        work.Token.ThrowIfCancellationRequested();
        var merged = (page == 1 ? found.Concat(State.Revisions) : State.Revisions.Concat(found)).DistinctBy(r => r.Commit).ToList();
        State.Revisions.Clear();
        State.Revisions.AddRange(merged);
        if (page == 1 && found.Count > 0) State.RevisionsChecked = Now();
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
