using System.Diagnostics;
using System.Net;

namespace Rf4Hub;

internal static class UnifiedEntry
{
    internal static void Apply(ProcessStartInfo start, World world, string root)
    {
        start.Environment["RF4_HUB_MANAGED"] = "1";
        start.Environment["RF4_HUB_WORLD_ID"] = world.Id;
        start.Environment["RF4_HUB_WORLD_ROOT"] = root;
        start.Environment["RF4_HUB_SURFACE"] = "hub";
    }

    // Only the explicitly selected session inherits these gateway overrides.
    // rf4ss filters non-LAN peers. Admin, metrics and the tunnel stay on loopback.
    internal static void HostLan(ProcessStartInfo start)
    {
        start.Environment["RF4_HUB_ROOM"] = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        start.Environment["RF4_GATEWAY_LOGIN_ADDR"] = "0.0.0.0:443";
        start.Environment["RF4_GATEWAY_REALTIME_ADDR"] = "0.0.0.0:9341";
        start.Environment["RF4_GATEWAY_ADVERTISE_HOST"] = "auto";
        start.Environment["RF4_GATEWAY_PIN_ADVERTISE_HOST"] = "false";
        start.Environment["RF4_GATEWAY_LOGIN_PASSWORD"] = "";
        start.Environment["RF4_GATEWAY_PLAYER_REGISTER"] = "false";
    }

    internal static string ComponentRoot { get; set; } = AppContext.BaseDirectory;
    internal static string LauncherPath => Combine(ComponentRoot, "compatibility", "bin", "launcher.exe");
    internal static string SupervisorPath(string root) => Combine(root, "hub-runtime", "launcher.exe");

    // Keep ownership by world path (including after a Hub restart), without replacing
    // the service archive's indexed launcher or executing an old automatic updater.
    internal static ProcessStartInfo Supervisor(string root, string source, Work work)
    {
        var server = Combine(root, "server");
        var exe = SupervisorPath(root);
        Disk.NoLinks(source);
        Disk.NoLinks(exe);
        Require(File.Exists(source), "缺少 Hub 服务组件，请重新解压完整桌面包。");
        Directory.CreateDirectory(GetDirectoryName(exe)!);
        using var locked = File.OpenRead(source);
        var digest = Disk.Sha(source);
        if (!File.Exists(exe) || Disk.Sha(exe) != digest)
        {
            var temp = exe + "." + Guid.NewGuid().ToString("N");
            try
            {
                Require(Disk.Transfer(source, temp, "launcher.exe", work).Sha256 == digest,
                    "服务版本已变化，请重新检查。");
                File.Move(temp, exe, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        var start = new ProcessStartInfo(exe) { WorkingDirectory = server, UseShellExecute = false, CreateNoWindow = true };
        // Old components reject this flag before starting any services.
        start.ArgumentList.Add("-hub-managed");
        start.ArgumentList.Add("-bin-dir");
        start.ArgumentList.Add(Combine(server, "bin"));
        return start;
    }

    internal static string LoginPath => Combine(ComponentRoot, "compatibility", "bin", "join.exe");

    internal static bool LoginReady()
    {
        try { CheckLogin(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or HubError or JsonException) { return false; }
    }

    internal static void CheckLogin(bool verifyBinary = false)
    {
        Disk.NoLinks(LoginPath);
        Require(File.Exists(LoginPath), "缺少登录组件 compatibility/bin/join.exe。请检查安全软件的隔离记录，并核对 RF4 Hub 安装包。");
        var manifest = Combine(ComponentRoot, "compatibility", "rf4hub-compatibility.json");
        Disk.NoLinks(manifest);
        if (!File.Exists(manifest)) return;
        const string incompatible = "登录组件版本不匹配，请重新解压完整的 Hub 安装包。";
        var info = Disk.Read<JsonElement>(manifest, 65536);
        Require(info.ValueKind == JsonValueKind.Object &&
            info.TryGetProperty("session_protocol", out var protocol) && protocol.ValueKind == JsonValueKind.Number &&
            protocol.TryGetInt32(out var version) && version == 1 &&
            info.TryGetProperty("session_sha256", out var hash) && hash.ValueKind == JsonValueKind.String &&
            hash.GetString() is { Length:64 } digest && (!verifyBinary || Disk.Sha(LoginPath) == digest), incompatible);
    }

    internal static bool LanAddress(IPAddress ip) => ip.GetAddressBytes() switch
    {
        [10 or 25 or 26, _, _, _] or [192, 168, _, _] or [172, >= 16 and <= 31, _, _] or
        [100, >= 64 and <= 127, _, _] or [198, 18 or 19, _, _] or [169, 254, _, _] => true,
        _ => false
    };

    internal static bool PublicKey(string key) =>
        key.Length == 44 && Convert.TryFromBase64String(key, new byte[32], out var size) && size == 32;

    internal static ProcessStartInfo GuestCommand(string invitation = "")
    {
        var start = new ProcessStartInfo(LoginPath) { WorkingDirectory = GetDirectoryName(LoginPath)!, UseShellExecute = false };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("RF4_", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(key);
        start.Environment["RF4_HUB_MANAGED"] = "1";
        start.Environment["RF4_HUB_SURFACE"] = "lan";
        if (!string.IsNullOrWhiteSpace(invitation))
        {
            var parts = invitation.Trim().Split('|');
            Require(parts.Length is 2 or 6 && PublicKey(parts[1]) &&
                IPEndPoint.TryParse(parts[0], out var endpoint) && endpoint.Port > 0 &&
                LanAddress(endpoint.Address) && endpoint.ToString() == parts[0], "请粘贴房主提供的完整局域网邀请。");
            start.ArgumentList.Add("--server");
            start.ArgumentList.Add(parts[0]);
            start.ArgumentList.Add("--config-key");
            start.ArgumentList.Add(parts[1]);
            if (parts.Length == 6)
            {
                Require(System.Text.RegularExpressions.Regex.IsMatch(parts[2], @"\A[A-Za-z0-9_]{3,20}\z") &&
                    parts[3].Length == 64 && parts[3].All(char.IsAsciiHexDigit) && parts[5] == "4.0.25034",
                    "邀请不完整或游戏版本不匹配，请向房主索取新邀请。");
                Require(long.TryParse(parts[4],out long until) && until > DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    "邀请已过期，请房主重新邀请。");
            }
        }
        return start;
    }
}
