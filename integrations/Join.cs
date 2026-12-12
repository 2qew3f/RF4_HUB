using System.Diagnostics;
using System.Text.Json.Nodes;
namespace Rf4Hub;

public sealed partial class Vault
{
    private const string JoinAddress = "127.0.0.1:443";
    private const string JoinEndpoint = "https://" + JoinAddress + "/.well-known/rf4-join.json";

    // The controller (launcher.exe) starts and supervises services. The local
    // login window (join.exe) reads its own adjacent join.json, not config.yaml.
    internal void BindLogin(World w, string server)
    {
        var package = State.Package(w.Setup.ServerId);
        var index = Index("packages", package.Id);
        var join = index.Where(f => f.Path is "bin/join.exe" or "bin/join.json").ToList();
        Require(join.Count == 2 && Disk.Digest(index) == package.Digest, "完整包缺少 OFCL 登录器或版本信息。");
        VerifyFiles(PackagePath(package.Id), join, new(), "核对社区登录器");
        var path = Combine(server, "bin", "join.json");
        Disk.NoLinks(path);
        var node = Disk.Read<JsonObject>(Combine(PackagePath(package.Id), "bin", "join.json"), 131072);
        if (File.Exists(path))
        {
            var preferences = Disk.Read<JsonObject>(path, 131072);
            // The player's login remains in OFCL. Preserve OFCL-managed UI
            // preferences; never read or supply a password for the user.
            foreach (string field in new[] { "language", "system_language", "theme", "accent_color", "account" })
                if (preferences[field] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length <= 256)
                    node[field] = text;
        }
        node["game_path"] = Configuration.GameExe(WorldPath(w.Id));
        node["region"] = w.Setup.Region;
        node["server"] = JoinAddress;
        node["config_url"] = JoinEndpoint;
        node["cert"] = Combine(WorldPath(w.Id), "server", "certs", "server.crt");
        Disk.Write(path, node);
    }

    internal ProcessStartInfo LoginCommand(World w)
    {
        var root = WorldPath(w.Id);
        var server = Combine(root, "server");
        var bin = Combine(server, "bin");
        BindLogin(w, server);
        var start = new ProcessStartInfo(Combine(bin, "join.exe")) { WorkingDirectory = bin, UseShellExecute = false };
        start.ArgumentList.Add("--server");
        start.ArgumentList.Add(JoinAddress);
        start.ArgumentList.Add("--region");
        start.ArgumentList.Add(w.Setup.Region);
        LocalEnvironment(start, w);
        return start;
    }
    private static void LocalEnvironment(ProcessStartInfo start, World w)
    {
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("RF4_", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(key);
        if (w.Setup.HasClient)
            start.Environment["RF4_OFCM_PRIVATE_SERVER_ONLY"] = "1";
    }

    public LiveState Login(string id, Work work, bool alreadyChecked = false)
    {
        var w = State.World(id);
        Standalone.RequireLaunch(State.Base(w.Setup.BaseId), Combine(WorldPath(id), "client"));
        if (!alreadyChecked)
            CheckWorld(id, work, false);
        var live = Runtime();
        Require(live.WorldId == id && live.Ready && live.Status != "game", "请等待本环境的服务就绪，再打开登录器。");
        if (live.Status == "joining")
        {
            FocusLogin(id);
            return live;
        }
        if (!alreadyChecked)
            ActivateAssets(w, work);
        var start = LoginCommand(w);
        work.Report("打开 OFCL 本地登录器");
        using var process = Process.Start(start) ?? throw new HubError("无法打开 OFCL 登录器。");
        if (process.WaitForExit(400))
            throw new HubError("登录器提前退出，请打开控制中心检查本机配置。");
        Commit("打开 OFCL 登录器", w.Name, id);
        return Runtime();
    }
    public void FocusLogin(string id)
    {
        var exe = Combine(WorldPath(State.World(id).Id), "server", "bin", "join.exe");
        foreach (var item in Processes().Where(x => x.Name == "join" && CI.Equals(x.Path, exe)))
        {
            using var p = Process.GetProcessById(item.Id);
            if (!CI.Equals(p.MainModule?.FileName, exe) || p.MainWindowHandle == IntPtr.Zero)
                continue;
            if (IsIconic(p.MainWindowHandle))
                ShowWindowAsync(p.MainWindowHandle, 9);
            SetForegroundWindow(p.MainWindowHandle);
            return;
        }
        throw new HubError("登录器正在初始化，请稍后重试。");
    }
}
