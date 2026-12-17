using System.Diagnostics;
using System.Net.NetworkInformation;

namespace Rf4Hub;

internal sealed record Running(string Name, int Id, string? Path, DateTime? Started);
public sealed partial class Vault
{
    private static readonly int[] DefaultPorts = [443, 7515, 9341, 9401, 9500, 9501, 9502, 9503, 8080];
    private static IEnumerable<Running> Processes()
    {
        foreach (string name in new[] { "rf4_x64", "launcher", "join", "gameserver", "gateway", "admin", "seed" })
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                using (p)
                {
                    string? path;
                    DateTime? started = null;
                    try
                    {
                        path = p.MainModule?.FileName;
                        if (name == "rf4_x64")
                            started = p.StartTime.ToUniversalTime();
                    }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                    {
                        path = null;
                    }
                    if (name is "launcher" or "join" && path != null && !File.Exists(Combine(GetDirectoryName(path)!, "gateway.exe")))
                        continue;
                    yield return new(name, p.Id, path, started);
                }
            }
        }
    }
    internal static void EnsurePathIdle(string root)
    {
        foreach (var p in Processes())
            Require(p.Path != null && !Disk.Inside(root, p.Path), "请在社区控制中心退出本环境的游戏和服务后重试。");
    }
    private void EnsureOffline(string id) => EnsurePathIdle(WorldPath(id));
    public LiveState Runtime()
    {
        var active = Processes().ToList();
        var all = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(x => x.Port).ToHashSet();
        var conflicts = DefaultPorts.Where(all.Contains).ToArray();
        var id = State.Worlds.OrderByDescending(x => x.LastRun).FirstOrDefault(w =>
            active.Any(p => p.Path != null && Disk.Inside(WorldPath(w.Id), p.Path)))?.Id;
        var current = id == null ? [] : active.Where(p => p.Path != null && Disk.Inside(WorldPath(id), p.Path)).ToArray();
        bool launcher = current.Any(p => p.Name == "launcher");
        bool joining = current.Any(p => p.Name == "join");
        var since = current.FirstOrDefault(p => p.Name == "rf4_x64")?.Started;
        bool running = since.HasValue;
        bool external = active.Any(p => p.Name is "rf4_x64" or "join" or "launcher");
        string status = running ? "game" : joining ? "joining" : launcher ? "launcher" : id != null ? "service" : external || conflicts.Length != 0 ? "occupied" : "idle";
        return new(id, status, status != "idle", current.Select(x => x.Name).ToArray(), conflicts,
            launcher && all.Contains(9500) ? "http://127.0.0.1:9500/" : null,
            launcher && all.Contains(9500) && current.Any(x => x.Name == "admin") && current.Any(x => x.Name == "gateway") && current.Any(x => x.Name == "gameserver") && all.Contains(443) && all.Contains(9341),
            since, since.HasValue && DateTime.UtcNow - since.Value < TimeSpan.FromSeconds(12),
            active.Count(p => p.Name == "rf4_x64") == (running ? 1 : 0));
    }
    public LiveState Start(string id, Work work) => StartEnvironment(id, work, true);
    internal LiveState StartEnvironment(string id, Work work, bool openLogin)
    {
        var w = State.World(id);
        Require(!w.Archived, "请先取消归档。");
        Standalone.RequireLaunch(State.Base(w.Setup.BaseId), Combine(WorldPath(id), "client"));
        var current = Runtime();
        if (current.WorldId == id && current.Panel != null && !current.Ready)
            return AwaitServices(w, work, openLogin, null);
        Require(!current.Busy, current.WorldId == id ? "该环境已启动。" : "已有游戏或服务占用本机端口，请在原控制中心停止后再切换。");
        Configuration.Rebase(WorldPath(id), w.Setup, State.Package(w.Setup.ServerId).Kind == "enhanced", AllowedApis(w.Setup));
        CheckWorld(id, work, false);
        ActivateAssets(w, work);
        var root = WorldPath(id);
        string server = Combine(root, "server");
        var start = new ProcessStartInfo(Combine(server, "bin", "launcher.exe"))
        {
            WorkingDirectory = server,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        start.ArgumentList.Add("-config");
        start.ArgumentList.Add("config.yaml");
        start.ArgumentList.Add("-panel-addr");
        start.ArgumentList.Add("127.0.0.1:9500");
        start.ArgumentList.Add("-no-browser");
        LocalEnvironment(start, w);
        BindLogin(w, server);
        work.Report("交给 OFCL 本地控制中心");
        var log = LauncherLog(w);
        var offset = File.Exists(log) ? new FileInfo(log).Length : 0;
        BeginDiagnostics(w);
        using var process = Process.Start(start) ?? throw new HubError("社区登录器启动失败。");
        if (process.WaitForExit(550))
            throw new HubError("OFCL 提前退出，请在诊断中检查配置和端口。");
        Commit("打开服务控制中心", w.Name, id);
        return AwaitServices(w, work, openLogin, offset);
    }
    public void RememberGame(LiveState current)
    {
        if (current.Status != "game" || current.Launching || current.WorldId == null)
            return;
        var w = State.World(current.WorldId);
        State.Worlds[State.Worlds.IndexOf(w)] = w with
        {
            LastRun = current.GameSince?.ToString("O") ?? Now()
        };
        Commit("游戏进程持续运行", w.Name, w.Id);
    }
    public void Focus(string id)
    {
        var actual = Runtime();
        Require(actual.WorldId == id && actual.Panel != null, "OFCL 控制中心暂未就绪。");
        Process.Start(new ProcessStartInfo("http://127.0.0.1:9500/") { UseShellExecute = true });
    }
}
