using System.Net;
using System.Net.Http.Json;

namespace Rf4Hub;

internal sealed record SoloAccount(string Key, string Account, string Kind, string Profile = "", bool Disabled = false);
internal sealed record SoloResult(SoloAccount[]? Accounts = null, string? Login = null, bool Denied = false,
    string? Account = null, bool Restart = false, bool Disabled = false, bool ForgetFailed = false);

// A short-lived account list belongs to a single player prompt and admin process.
// Keep bearer credentials, 64-bit IDs, profile generations and notes out of the UI.
internal sealed class SoloAccounts(HttpClient client, string config, Action verify)
{
    private sealed record Target(SoloAccount Row, long UserId = 0, string Instance = "", string Profile = "");
    private readonly Dictionary<string, Target> targets = [];
    private string auth = "";
    private string checksum = "";
    internal bool RestartRequired { get; private set; }
    internal string Player { get; private set; } = "";

    private async Task<JsonElement> Call(string path, object? body, CancellationToken cancel)
    {
        verify();
        using var message = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post,
            "http://127.0.0.1:8080/api/" + path);
        if (body != null) message.Content = JsonContent.Create(body);
        if (auth != "") message.Headers.Authorization = new("Bearer", auth);
        using var response = await client.SendAsync(message, cancel);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            auth = "";
            targets.Clear();
            return default;
        }
        if (response.StatusCode == HttpStatusCode.Conflict && path == "accounts")
            throw new HubError("这个账号已被使用或保留，请换一个名字。");
        if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound && path == "accounts/update")
            throw new HubError("该账号已变化，请重新打开账号管理。");
        Require(response.IsSuccessStatusCode, "本地账号操作失败，请检查服务状态和账号信息。");
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancel);
    }

    internal async Task<SoloResult> Execute(string command, string account, string password, string target, CancellationToken cancel)
    {
        verify();
        Require(!RestartRequired, "本地配置已变化，请重启本地服务后重试。");
        Disk.NoLinks(config);
        var digest = Disk.Sha(config);
        var settings = Configuration.Accounts(config);
        SoloResult Login(bool denied) => new(Login: settings.Admin, Denied: denied);
        if (command is "soloAccounts" or "soloAdminLogin")
        {
            auth = "";
            targets.Clear();
            if (command == "soloAccounts")
            {
                if (!settings.DefaultAdmin) return Login(false);
                (account, password) = ("admin", "admin123");
            }
            Require(account == settings.Admin && password.Length is > 0 and <= 256, "请填写账号和密码");
            var login = await Call("login", new { username = account, password }, cancel);
            if (login.ValueKind == JsonValueKind.Undefined) return Login(true);
            auth = login.GetProperty("token").GetString() ?? "";
            Require(auth != "", "管理登录未成功。");
            var list = await Call("accounts", null, cancel);
            if (auth == "") return Login(true);
            foreach (var item in list.EnumerateArray())
            {
                string Text(string key) => item.TryGetProperty(key, out var value) ? value.GetString() ?? "" : "";
                var row = new SoloAccount(NewId(), Text("username"), "player", Text("profile_name"), Text("status") == "disabled");
                var uid = item.GetProperty("userid").GetInt64();
                Require(uid > 0 && row.Account != "" && Text("account_instance") != "" && item.TryGetProperty("profile_instance", out _),
                    "此服务端缺少安全改密所需的账号信息，请更新服务端。");
                targets.Add(row.Key, new(row, uid, Text("account_instance"), Text("profile_instance")));
            }
            if (settings.Player != "" && !targets.Values.Any(t => CI.Equals(t.Row.Account, settings.Player)))
            {
                var row = new SoloAccount(NewId(), settings.Player, "gateway");
                targets.Add(row.Key, new(row));
            }
            var admin = new SoloAccount(NewId(), settings.Admin, "admin");
            targets.Add(admin.Key, new(admin));
            checksum = digest;
            return new(Accounts: targets.Values.Select(t => t.Row).ToArray());
        }

        if (auth == "" || checksum == "") return Login(false);
        Require(checksum == digest, "本地配置已变化，请重启本地服务后重试。");
        Require(Encoding.UTF8.GetByteCount(password) is >= 6 and <= 64 && !password.Any(char.IsControl),
            "密码须为 6 至 64 个 UTF-8 字节，不能包含控制字符。");
        if (command == "soloCreate")
        {
            account = account.Trim();
            Require(account.Length is >= 3 and <= 20 && account.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'),
                "账号须为 3 至 20 位英文字母、数字或下划线。");
            await Call("accounts", new { username = account, password }, cancel);
            return auth == "" ? Login(true) : new(Account: account);
        }

        Require(command == "soloReset", "此操作不受支持。");
        Require(targets.TryGetValue(target, out var selected), "该账号已变化，请重新打开账号管理。");
        var entry = selected.Row;
        if (entry.Kind == "player")
        {
            await Call("accounts/update", new { userid = selected.UserId, account_instance = selected.Instance,
                profile_instance = selected.Profile, password }, cancel);
            if (auth == "") return Login(true);
        }
        else
        {
            // Check the bearer again before making a change outside the account API.
            await Call("accounts", null, cancel);
            if (auth == "") return Login(true);
            cancel.ThrowIfCancellationRequested();
            Configuration.ChangePassword(config, checksum, entry.Kind == "admin", password, verify);
            RestartRequired = true;
            Player = entry.Kind == "gateway" ? entry.Account : "";
            auth = "";
            targets.Clear();
        }
        return new(Account: entry.Kind == "admin" ? "" : entry.Account, Restart: RestartRequired, Disabled: entry.Disabled);
    }
}
