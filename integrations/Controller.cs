using System.Net;
using System.Text.Json.Serialization;

namespace Rf4Hub;

public record ServiceInfo(string Name, string State, int Pid, int Restarts, long Seconds, string Version = "",
    string Commit = "", bool Changed = false, string OverlayCommit = "", string OverlayApi = "", bool Ready = false);
public record ControlSummary(bool PathMatches, bool RegionMatches, bool AdminReady,
    bool HasError, ServiceInfo[] Services, bool SeedFailed = false, ModStatus? Mods = null, string Installed = "",
    string Assistant = "", string Fault = "", string AssistantVersion = "", string InstalledOverlay = "", string InstalledApi = "")
{
    public bool Mixed => Services.Where(p => p.Version.Length > 0)
        .Select(p => (p.Version, p.Commit, p.OverlayCommit, p.OverlayApi)).Distinct().Skip(1).Any();
    private bool Complete => Services.Length == 3 && Services.Select(s => s.Name).Distinct().Count() == 3;
    public bool Ready => Complete && PathMatches && RegionMatches && AdminReady && !Mixed && Services.All(s => s.Ready);
    public ServiceInfo? Running => Complete && !Mixed && Services.All(s => s.State == "running" && s.Version.Length > 0)
        ? Services[0] : null;
}

public sealed partial class Vault
{
    private static readonly HttpClient LocalController = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false
    })
    {
        Timeout = TimeSpan.FromSeconds(4),
        MaxResponseContentBufferSize = 512 * 1024
    };

    public async Task<ControlSummary> Controller(string id, CancellationToken token)
    {
        var live = Runtime();
        Require(live.WorldId == id && live.Panel != null, "此环境的服务控制中心尚未就绪。");
        var world = State.World(id);
        var result = await ReadController(world, 9500, token);
        if (result.PathMatches && result.RegionMatches)
            result = await CheckReadiness(result, ListenerOwners.Read(), LocalController, token);
        if (live.Ready && result.PathMatches && result.RegionMatches && State.Package(world.Setup.ServerId).Kind == "enhanced")
            result = result with { Mods = await ReadModStatus(id, token) };
        Require(Runtime().WorldId == id, "当前运行的环境已变化，请刷新。");
        return result;
    }

    internal static async Task<ControlSummary> CheckReadiness(ControlSummary summary,
        IReadOnlySet<(int Port, int Pid)> sockets, HttpClient http, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        stop.CancelAfter(1500);
        async Task<ServiceInfo> Probe(ServiceInfo service)
        {
            int port = service.Name switch { "gateway"=>9501, "gameserver"=>9502, "admin"=>9503, _=>0 };
            if (service.State!="running" || port==0 || service.Pid<=0 || !sockets.Contains((port,service.Pid)))
                return service with { Ready = false };
            try
            {
                using var response = await http.GetAsync($"http://127.0.0.1:{port}/readyz",stop.Token);
                return service with { Ready = response.StatusCode==HttpStatusCode.OK };
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !token.IsCancellationRequested)
            { return service with { Ready = false }; }
        }
        var services = await Task.WhenAll(summary.Services.Select(Probe));
        return summary with { Services = services, AdminReady = summary.AdminReady && services.Any(s => s.Name == "admin" && s.Ready) };
    }

    public async Task RetryAdmin(string id, CancellationToken token)
    {
        var live=Runtime();
        Require(live.WorldId==id && live.Panel!=null && !live.Active.Contains("admin") &&
            !live.Active.Contains("seed"), "后台正在运行或初始化，请刷新状态。");
        var status=await Controller(id,token);
        Require(status.PathMatches && status.RegionMatches && !status.AdminReady && Runtime().WorldId==id,
            "房间信息已变化，请刷新状态。");
        using var request=new HttpRequestMessage(HttpMethod.Post,"http://127.0.0.1:9500/api/admin/retry");
        request.Headers.Add("X-RF4-Hub","1");
        using var response=await LocalController.SendAsync(request,token);
        Require(response.IsSuccessStatusCode,"管理后台未能启动，请查看服务状态。");
    }

    // Only expose a small set of typed fields. Compatibility status may include local
    // paths, operator names, raw errors, update URLs and third-party processes.
    internal async Task<ControlSummary> ReadController(World world, int port, CancellationToken token)
    {
        try
        {
            using var response = await LocalController.GetAsync($"http://127.0.0.1:{port}/api/status", token);
            Require(response.StatusCode == HttpStatusCode.OK, "控制中心暂时无法提供状态，请稍后重试。");
            var bytes = await response.Content.ReadAsByteArrayAsync(token);
            return ProjectController(world, bytes);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !token.IsCancellationRequested)
        {
            throw new HubError("暂时无法读取本机服务状态，请返回 RF4 Hub 重试。");
        }
    }

    internal ControlSummary ProjectController(World world, ReadOnlySpan<byte> bytes)
    {
        var snapshot = JsonSerializer.Deserialize<OfclSummary>(bytes, Disk.Json);
        Require(snapshot?.Procs != null && !string.IsNullOrWhiteSpace(snapshot.GamePath), "控制中心返回了不兼容的状态。");
        var services = snapshot.Procs.Where(p => p?.Name is "gameserver" or "gateway" or "admin").ToArray();
        Require(services.DistinctBy(p => p.Name).Count() == services.Length, "控制中心返回了不兼容的状态。");
        var results = services.Select(p =>
        {
            var b = p.State == "running" ? p.Build : null;
            return new ServiceInfo(p.Name, p.State is "running" or "starting" or "failed" or "backoff" or "stopped" ? p.State : "unknown",
                p.Pid, p.Restarts, (long)Math.Clamp(p.Uptime, 0, int.MaxValue), Label(b?.Version), Label(b?.Commit),
                p.Changed, Label(b?.OverlayCommit), Label(b?.OverlayApi));
        }).ToArray();
        var package = State.Packages.Find(p => p.Id == world.Setup.ServerId);
        var enhanced = package?.Kind == "enhanced" ? package : null;
        return new(CI.Equals(Configuration.GameExe(WorldPath(world.Id)), GetFullPath(snapshot.GamePath)),
            snapshot.Region == world.Setup.Region, snapshot.AdminReady, !string.IsNullOrWhiteSpace(snapshot.Error) &&
            !(results.Length == 3 && results.All(x => x.State == "running")), results,
            snapshot.Error?.StartsWith("seed.exe 初始化失败", StringComparison.Ordinal) == true,
            Installed: package?.Version ?? "", Assistant: Label(snapshot.Launcher?.Commit), Fault: Label(snapshot.Failure?.Kind),
            AssistantVersion: Label(snapshot.Launcher?.Version),
            InstalledOverlay: HashId(enhanced?.Source) ? enhanced!.Source : "", InstalledApi: Label(enhanced?.ServerApi));
    }

    private sealed record OfclSummary([property: JsonPropertyName("game_path")] string GamePath,
        [property: JsonPropertyName("game_region")] string Region,
        [property: JsonPropertyName("admin_ready")] bool AdminReady,
        [property: JsonPropertyName("last_error")] string? Error, OfclProc[] Procs,
        [property: JsonPropertyName("launcher_build")] ProcessBuild? Launcher,
        [property: JsonPropertyName("last_failure")] FailureKind? Failure);
    private static string Label(string? value) => value is {Length: >0 and <= 80} &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '.' or '_' or '-') ? value : "";
    private sealed record ProcessBuild(string? Version, string? Commit,
        [property: JsonPropertyName("overlay_commit")] string? OverlayCommit,
        [property: JsonPropertyName("overlay_api")] string? OverlayApi);
    private sealed record FailureKind(string? Kind);
    private sealed record OfclProc(string Name, string State, int Pid, int Restarts,
        [property: JsonPropertyName("uptime_s")] double Uptime,
        [property: JsonPropertyName("running_build")] ProcessBuild? Build,
        [property: JsonPropertyName("exe_changed")] bool Changed);
}
