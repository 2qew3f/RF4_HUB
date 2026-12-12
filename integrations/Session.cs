using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Rf4Hub;

public record Negotiation(string Status, DateTime? Written = null);

public sealed partial class Vault
{
    private static string UnityLog => GetFullPath(Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "..", "LocalLow", "Russian Fishing LLC", "Russian Fishing 4", "Player.log"));

    internal static string ExitHint(string tail)
    {
        if (tail.Contains("Steamworks not running", StringComparison.OrdinalIgnoreCase))
            return "游戏尝试使用 Steam。请检查客户端渠道，选择独立版 CN 副本。";
        if (tail.Contains("Locale initialization failed", StringComparison.OrdinalIgnoreCase))
            return "客户端语言初始化失败。请核对独立版完整性和启动区域。";
        return "游戏在启动阶段退出。若并非手动关闭，请检查客户端和本机服务状态。";
    }
    public JobEvent? RecordEarlyExit(LiveState previous)
    {
        if (!previous.Launching || previous.GameSince == null || previous.WorldId == null ||
            !State.Worlds.Exists(w => w.Id == previous.WorldId))
            return null;
        var hint = ExitHint("");
        var log = UnityLog;
        try
        {
            if (previous.ExclusiveGame && File.Exists(log) && File.GetLastWriteTimeUtc(log) >= previous.GameSince)
            {
                Disk.NoLinks(log);
                using var stream = File.Open(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var bytes = new byte[Math.Min(131072, stream.Length)];
                stream.Position = stream.Length - bytes.Length;
                stream.ReadExactly(bytes);
                hint = ExitHint(Encoding.UTF8.GetString(bytes));
            }
        }
        catch (Exception err) when (err is IOException or UnauthorizedAccessException or HubError) { }
        Commit("游戏提前退出", hint, previous.WorldId, "error");
        return State.Events[0];
    }

    // OFCM emits details next to the marker. Never forward lines, credentials,
    // usernames, tokens or the response body to the UI or report.
    public Negotiation LatestNegotiation(string id)
    {
        var w = State.World(id);
        if (!w.Setup.HasClient || State.Package(w.Setup.ServerId).Kind != "enhanced")
            return new("off");
        string log = Combine(WorldPath(id), "client", "BepInEx", "LogOutput.log");
        try
        {
            if (!File.Exists(log))
                return new("none");
            Disk.NoLinks(log);
            using var data = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long end = data.Length;
            data.Position = Math.Max(0, end - 524288);
            var bytes = new byte[end - data.Position];
            data.ReadExactly(bytes);
            var tail = Encoding.UTF8.GetString(bytes);
            (string Marker, string Status)[] keys = [
                ("OFCM negotiation started:","pending"),
                ("OFCM negotiation setup failed:","error"),
                ("OFCM negotiation endpoint returned","error"),
                ("OFCM negotiation waiting for","pending"),
                ("OFCM content accepted by server:","accepted"),
                ("OFCM content rejected by server:","rejected")
            ];
            var match = keys.Select(x => (Index: tail.LastIndexOf(x.Marker, StringComparison.Ordinal), x.Status))
                .OrderByDescending(x => x.Index).First();
            return new(match.Index >= 0 ? match.Status : "none", File.GetLastWriteTimeUtc(log));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or HubError) { return new("unavailable"); }
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr window, int command);
    public void ReturnToGame(string id)
    {
        var root = WorldPath(State.World(id).Id);
        var exe = Configuration.GameExe(root);
        foreach (var item in Processes().Where(x => x.Name == "rf4_x64" && CI.Equals(x.Path, exe)))
        {
            using var p = Process.GetProcessById(item.Id);
            if (!CI.Equals(p.MainModule?.FileName, exe) || p.MainWindowHandle == IntPtr.Zero)
                continue;
            if (IsIconic(p.MainWindowHandle))
                ShowWindowAsync(p.MainWindowHandle, 9);
            SetForegroundWindow(p.MainWindowHandle);
            return;
        }
        throw new HubError("游戏窗口尚未准备好，请在加载完成后再试。");
    }
}
