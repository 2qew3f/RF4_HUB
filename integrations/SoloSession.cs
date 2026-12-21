namespace Rf4Hub;

public sealed partial class Vault
{
    private (Running Host, SoloAccounts Manager)? soloAccounts;

    internal static bool CanManageSolo(LiveState live, string id) =>
        id != "" && live.WorldId == id && live.Ready && !live.Lan && live.Status == "launcher" && live.ExclusiveGame;

    private Running SoloHost(string id, string token)
    {
        var pending = pendingPlayer ?? throw new HubError("登录请求已失效，请重新启动游戏。");
        Require(pending.Token == token && pending.Until > DateTime.UtcNow && !pending.Target.Lan &&
            pending.Target.World == id && id != "", "登录请求已失效，请重新启动游戏。");
        var active = Processes().ToList();
        Require(CanManageSolo(Runtime(active), id), "请从当前单机存档的玩家登录窗口进入账号管理。");
        var exe = Combine(WorldPath(id), "server", "bin", "admin.exe");
        var host = active.FirstOrDefault(p => p.Name == "admin" && CI.Equals(p.Path, exe));
        var owners = ListenerOwners.Read(requireComplete: true).Where(s => s.Port == 8080).ToArray();
        Require(host?.Started != null && host.Started <= pending.Until.AddMinutes(-10) &&
            owners.Length > 0 && owners.All(s => s.Pid == host.Id) &&
            !ListenerOwners.Read(wildcardOnly: true).Contains((8080, host.Id)), "管理服务已变化，请重新登录。");
        return host;
    }

    internal async Task<SoloResult> ManageSolo(string id, string token, string command, string account,
        string password, string target, Work work)
    {
        var host = SoloHost(id, token);
        void Verify() => Require(SoloHost(id, token) == host, "管理服务已变化，请重新登录。");
        soloAccounts ??= (host, new SoloAccounts(RoomClient, Combine(WorldPath(id), "server", "config.yaml"), Verify));
        Require(soloAccounts.Value.Host == host, "管理服务已变化，请重新登录。");
        SoloResult result;
        try
        {
            result = await soloAccounts.Value.Manager.Execute(command, account, password, target, work.Token);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or
            HttpRequestException or YamlDotNet.Core.YamlException || e is TaskCanceledException && !work.Token.IsCancellationRequested)
        {
            // Do not surface raw protocol responses or YAML text in errors or history.
            throw new HubError("本地账号操作未确认，请重新打开账号管理核对结果。");
        }
        if (command == "soloReset" && result.Account is { Length: > 0 } name)
        {
            try
            {
                if (SoloLogin(id) is { } saved && CI.Equals(saved.Account, name)) DeleteFavorite(saved.Id);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or HubError or JsonException)
            { return result with { ForgetFailed = true }; }
        }
        return result;
    }

    internal LiveState OpenSolo(string id, Work work)
    {
        var world = State.World(id);
        Require(!world.Archived, "请先取消归档。");
        var current = Runtime();
        if (!current.Busy) current = StartEnvironment(id, work, false);
        Require(CanManageSolo(current, id), "请先退出游戏并等待连接关闭。");
        soloAccounts = null;
        return PromptPlayer(new(id, JoinAddress, "", "", false), "", "");
    }

    internal LiveState RestartSolo(string id, string token, Work work)
    {
        var host = SoloHost(id, token);
        var session = soloAccounts ?? throw new HubError("登录请求已失效，请重新启动游戏。");
        Require(session.Host == host && session.Manager.RestartRequired,
            "请从当前单机存档的玩家登录窗口进入账号管理。");
        pendingPlayer = null;
        soloAccounts = null;
        StopEnvironment(id, work);
        StartEnvironment(id, work, false);
        // Restart services only. Never auto-launch the game with another saved login.
        return PromptPlayer(new(id, JoinAddress, "", "", false), session.Manager.Player, "");
    }
}
