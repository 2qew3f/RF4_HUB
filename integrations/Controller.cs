using System.Net;
using System.Text.Json.Serialization;

namespace Rf4Hub;

public record ServiceInfo(string Name, string State, int Pid, int Restarts, long Seconds, string Version = "", string Commit = "", bool Changed = false);
public record ControlSummary(bool PathMatches, bool RegionMatches, bool AdminReady,
    bool HasError, ServiceInfo[] Services, bool SeedFailed = false, ModStatus? Mods = null, string Installed = "", string Assistant = "", string Fault = "", bool Mixed = false);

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
        if (live.Ready && result.PathMatches && result.RegionMatches && State.Package(world.Setup.ServerId).Kind == "enhanced")
            result = result with { Mods = await ReadModStatus(id, token) };
        Require(Runtime().WorldId == id, "当前运行的环境已变化，请刷新。");
        return result;
    }

    internal static async Task<bool> ServicesReady(ControlSummary summary, CancellationToken token)
    {
        if (summary.Mixed || summary.Services.Select(s=>s.Name).Distinct().Count()!=3) return false;
        var sockets = ListenerOwners.Read();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        stop.CancelAfter(1500);
        async Task<bool> Probe(ServiceInfo service)
        {
            int port = service.Name switch { "gateway"=>9501, "gameserver"=>9502, "admin"=>9503, _=>0 };
            if (service.State!="running" || port==0 || !sockets.Contains((port,service.Pid))) return false;
            try
            {
                using var response = await LocalController.GetAsync($"http://127.0.0.1:{port}/readyz",stop.Token);
                return response.StatusCode==HttpStatusCode.OK;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !token.IsCancellationRequested)
            { return false; }
        }
        return (await Task.WhenAll(summary.Services.Select(Probe))).All(ready=>ready);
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
            var snapshot = JsonSerializer.Deserialize<OfclSummary>(bytes, Disk.Json);
            Require(snapshot?.Procs != null && !string.IsNullOrWhiteSpace(snapshot.GamePath), "控制中心返回了不兼容的状态。");
            var results = snapshot.Procs.Where(p => p.Name is "gameserver" or "gateway" or "admin")
                .Select(p => new ServiceInfo(p.Name, p.State is "running" or "starting" or "failed" or "backoff" or "stopped" ? p.State : "unknown",
                    p.Pid, p.Restarts, (long)Math.Clamp(p.Uptime, 0, int.MaxValue),
                    p.State == "running" ? Label(p.Build?.Version) : "",
                    p.State == "running" ? Label(p.Build?.Commit) : "", p.Changed)).ToArray();
            var mixed = results.Where(p => p.Version.Length > 0).Select(p => (p.Version,p.Commit)).Distinct().Count() > 1;
            return new(CI.Equals(Configuration.GameExe(WorldPath(world.Id)), GetFullPath(snapshot.GamePath)),
                snapshot.Region == world.Setup.Region, snapshot.AdminReady, !string.IsNullOrWhiteSpace(snapshot.Error) && !(results.Length == 3 && results.All(x => x.State == "running")), results,
                snapshot.Error?.StartsWith("seed.exe 初始化失败", StringComparison.Ordinal) == true,
                Installed: State.Packages.Find(p => p.Id == world.Setup.ServerId)?.Version ?? "",
                Assistant: Label(snapshot.Launcher?.Commit), Fault: Label(snapshot.Failure?.Kind), Mixed: mixed);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !token.IsCancellationRequested)
        {
            throw new HubError("暂时无法读取本机服务状态，请返回 RF4 Hub 重试。");
        }
    }

    private sealed record OfclSummary([property: JsonPropertyName("game_path")] string GamePath,
        [property: JsonPropertyName("game_region")] string Region,
        [property: JsonPropertyName("admin_ready")] bool AdminReady,
        [property: JsonPropertyName("last_error")] string? Error, OfclProc[] Procs,
        [property: JsonPropertyName("launcher_build")] ProcessBuild? Launcher,
        [property: JsonPropertyName("last_failure")] FailureKind? Failure);
    private static string Label(string? value) => value is {Length: >0 and <= 80} &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '.' or '_' or '-') ? value : "";
    private sealed record ProcessBuild(string? Version, string? Commit);
    private sealed record FailureKind(string? Kind);
    private sealed record OfclProc(string Name, string State, int Pid, int Restarts,
        [property: JsonPropertyName("uptime_s")] double Uptime,
        [property: JsonPropertyName("running_build")] ProcessBuild? Build,
        [property: JsonPropertyName("exe_changed")] bool Changed);
}
