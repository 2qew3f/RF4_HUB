using System.Diagnostics;
using System.Net;

namespace Rf4Hub;

public sealed partial class Vault
{
    internal string? FavoriteTestFolder { get; set; }
    internal string FavoritePath => Combine(FavoriteTestFolder ??
        Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RF4Hub", "Logins"),
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Root.ToUpperInvariant()))) + ".bin");

    internal object FavoriteList() => FavoriteVault.Read(FavoritePath).Select(x => new
    {
        x.Id, x.Name, x.World, x.Server, x.Key, x.Account, hasPassword = x.Password.Length > 0
    }).ToArray();

    internal static void ValidateFavorite(string server, string key, string account, string password)
    {
        Require(IPEndPoint.TryParse(server, out var ep) && ep.Port > 0 && ep.ToString() == server &&
            UnifiedEntry.LanAddress(ep.Address), "请输入可信局域网的 IPv4 地址和端口，例如 192.168.1.10:443。");
        Require(key == "" || UnifiedEntry.PublicKey(key), "房间公钥不完整，请重新粘贴房主的邀请。");
        Require(password == "" || key != "", "记住密码前，请粘贴房主邀请以核对房间身份。只收藏地址可留空密码。");
        Require(password == "" || account != "", "请填写玩家账号。");
    }

    internal string SaveFavorite(string id, string name, string world, string server, string key,
        string account, string password, bool clear)
    {
        var entries = FavoriteVault.Read(FavoritePath);
        var old = entries.Find(x => x.Id == id);
        Require(id == "" || old != null && old.World == world, "收藏已变化，请重新打开。");
        Require(old != null || entries.Count < 100, "最多保存 100 条登录收藏，请先移除不再使用的收藏。");
        account = account.Trim();
        Require(account.Length <= 128 && !account.Any(char.IsControl) &&
            password.Length is 0 or >= 6 and <= 256 && !password.Any(char.IsControl), "密码需为空或至少 6 个字符。");
        if (world != "")
        {
            var w = State.World(world);
            Require(!w.Archived && !entries.Any(x => x.World == world && x.Id != id), "请编辑这个存档已有的登录账号。");
            name = w.Name;
            server = JoinAddress;
            key = "";
        }
        else name = Title(name);
        if (clear) password = "";
        else if (old != null && password == "" && old.Password != "")
        {
            Require(old.Server == server && old.Key == key && old.Account == account,
                "地址、房间公钥或账号已更改，请重新输入密码或选择忘记密码。");
            password = old.Password;
        }
        if (world == "") ValidateFavorite(server, key, account, password);
        else Require(account != "" && password != "", "请填写这个存档的玩家账号和密码。");
        var saved = new SavedLogin { Id = old?.Id ?? NewId(), Name = name, Server = server,
            World = world, Key = key, Account = account, Password = password };
        entries.RemoveAll(x => x.Id == id);
        entries.Insert(0, saved);
        FavoriteVault.Write(FavoritePath, entries);
        return saved.Id;
    }

    internal void DeleteFavorite(string id)
    {
        var entries = FavoriteVault.Read(FavoritePath);
        Require(entries.RemoveAll(x => x.Id == id) == 1, "找不到这条收藏。");
        FavoriteVault.Write(FavoritePath, entries);
    }

    internal SavedLogin? SoloLogin(string world) =>
        FavoriteVault.Read(FavoritePath).Find(x => x.World == world && world != "");

    internal static ProcessStartInfo FavoriteCommand(SavedLogin item)
    {
        Require(item.World == "", "单机账号只能用于原存档。");
        ValidateFavorite(item.Server, item.Key, item.Account, item.Password);
        var start = UnifiedEntry.GuestCommand(item.Key == "" ? "" : item.Server + "|" + item.Key);
        if (item.Key == "")
        {
            start.ArgumentList.Add("--server");
            start.ArgumentList.Add(item.Server);
        }
        return start;
    }

    // Only the selected child receives the short-lived pipe. No password in
    // arguments, environment, clipboard, login JSON or responses to the WebView.
    internal static Process StartLoginProcess(ProcessStartInfo start, SavedLogin? saved)
    {
        if (saved == null || saved.Account == "")
            return Process.Start(start) ?? throw new HubError("无法打开登录窗口。");
        start.RedirectStandardInput = true;
        start.Environment["RF4_HUB_LOGIN_PIPE"] = "1";
        var process = Process.Start(start) ?? throw new HubError("无法打开登录窗口。");
        try
        {
            using var stream = process.StandardInput.BaseStream;
            JsonSerializer.Serialize(stream, new { saved.Server, saved.Account, saved.Password, saved.World, saved.Key }, Disk.Json);
            return process;
        }
        catch { process.Dispose(); throw; }
    }

    internal void JoinFavorite(string id)
    {
        var saved = FavoriteVault.Read(FavoritePath).Find(x => x.Id == id)
            ?? throw new HubError("找不到这条收藏。");
        OpenGuest(FavoriteCommand(saved), saved);
    }
}
