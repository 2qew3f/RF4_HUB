using System.Net;
using System.Text.Json.Serialization;

namespace Rf4Hub;

public record ServiceInfo(string Name, string State, int Pid, int Restarts, long Seconds);
public record ControlSummary(bool PathMatches, bool RegionMatches, bool AdminReady,
    bool HasError, ServiceInfo[] Services, bool SeedFailed = false, ModStatus? Mods = null);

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
                    p.Pid, p.Restarts, (long)Math.Clamp(p.Uptime, 0, int.MaxValue))).ToArray();
            return new(CI.Equals(Configuration.GameExe(WorldPath(world.Id)), GetFullPath(snapshot.GamePath)),
                snapshot.Region == world.Setup.Region, snapshot.AdminReady, !string.IsNullOrWhiteSpace(snapshot.Error) && !(results.Length == 3 && results.All(x => x.State == "running")), results,
                snapshot.Error?.StartsWith("seed.exe 初始化失败", StringComparison.Ordinal) == true);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !token.IsCancellationRequested)
        {
            throw new HubError("暂时无法读取本机服务状态，请返回 RF4 Hub 重试。");
        }
    }

    private sealed record OfclSummary([property: JsonPropertyName("game_path")] string GamePath,
        [property: JsonPropertyName("game_region")] string Region,
        [property: JsonPropertyName("admin_ready")] bool AdminReady,
        [property: JsonPropertyName("last_error")] string? Error, OfclProc[] Procs);
    private sealed record OfclProc(string Name, string State, int Pid, int Restarts,
        [property: JsonPropertyName("uptime_s")] double Uptime);
}
