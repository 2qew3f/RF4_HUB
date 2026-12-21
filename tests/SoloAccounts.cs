using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private sealed class SoloFeed : HttpMessageHandler
    {
        internal int Calls;
        internal bool Deny, Conflict, Legacy;
        internal JsonElement Posted;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken ct)
        {
            Calls++;
            var uri = message.RequestUri!;
            if (uri.GetLeftPart(UriPartial.Authority) != "http://127.0.0.1:8080") throw new Exception("Unexpected host");
            if (message.Content != null) Posted = await message.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (Deny) return new(HttpStatusCode.Unauthorized);
            if (uri.AbsolutePath == "/api/login" && message.Headers.Authorization == null)
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { token = "test-bearer" }) };
            if (message.Headers.Authorization?.ToString() != "Bearer test-bearer") throw new Exception("No bearer");
            if (uri.AbsolutePath == "/api/accounts" && message.Method == HttpMethod.Get)
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new[] {
                    new { userid = 9_007_199_254_740_993L, username = "river", profile_name = "Lake",
                        note = "private-note", account_instance = Legacy ? "" : "instance-one",
                        profile_instance = "", status = "disabled" } }) };
            if (message.Method != HttpMethod.Post || uri.AbsolutePath is not ("/api/accounts" or "/api/accounts/update"))
                throw new Exception("Unexpected account call");
            if (Conflict) return new(HttpStatusCode.Conflict);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { username = "river" }) };
        }
    }

    private void CheckSoloAccounts()
    {
        const string id = "solo";
        var live = new LiveState(id, "launcher", true, ["admin"], [], null, true);
        Expect(Vault.CanManageSolo(live, id) && !Vault.CanManageSolo(live, "") && !Vault.CanManageSolo(live, "other") &&
            !Vault.CanManageSolo(live with { Lan = true }, id) && !Vault.CanManageSolo(live with { Ready = false }, id) &&
            !Vault.CanManageSolo(live with { Status = "game" }, id) && !Vault.CanManageSolo(live with { ExclusiveGame = false }, id),
            "account management only accepts the active solo login");
        const string yaml = "gateway:\n  login_account: player\n  login_password: player123\nadmin:\n  username: admin\n  password: admin123\nlog:\n  level: info\n";
        var path = Combine(temp, "solo.yaml");
        File.WriteAllText(path, yaml);
        using var feed = new SoloFeed();
        using var http = new HttpClient(feed);
        bool valid = true;
        void Verify() => Guard.Require(valid, "wrong process");
        var api = new SoloAccounts(http, path, Verify);
        SoloResult Call(string action, string name = "", string pass = "", string key = "") =>
            api.Execute(action, name, pass, key, default).GetAwaiter().GetResult();
        Expect(Call("soloCreate", "river", "fixture").Login == "admin" && feed.Calls == 0, "creation needs administrator verification");
        var view = Call("soloAccounts");
        var text = JsonSerializer.Serialize(view, Disk.Json);
        var rows = view.Accounts!;
        var player = rows.Single(x => x.Kind == "player");
        Expect(Configuration.HasDefaultPlayer(path) && rows.Length == 3 && player.Disabled && player.Profile == "Lake" &&
            new[] { "test-bearer", "private-note", "instance-one", "9007199254740993", "player123", "admin123" }.All(x => !text.Contains(x)),
            "solo list includes disabled players and both configuration accounts without secrets or server IDs");
        var calls = feed.Calls;
        Fails(() => Call("soloReset", pass: "fixture", key: "admin"), "unissued reset target rejected");
        Fails(() => Call("soloCreate", "x.x", "fixture"), "invalid username rejected locally");
        Fails(() => Call("soloCreate", "player1", new string('湖', 22)), "64-byte UTF-8 limit enforced");
        Fails(() => Call("soloCreate", "player1", "hello\nthere"), "control character rejected");
        Expect(feed.Calls == calls, "invalid changes never reach the server");
        Expect(Call("soloCreate", " angler_2 ", "fixture").Account == "angler_2" &&
            feed.Posted.EnumerateObject().Count() == 2 && feed.Posted.GetProperty("username").GetString() == "angler_2",
            "create uses the server's account endpoint without overwriting player metadata");
        var changed = Call("soloReset", pass: "newpass", key: player.Key);
        Expect(changed.Account == "river" && changed.Disabled && !changed.Restart && feed.Posted.EnumerateObject().Count() == 4 &&
            feed.Posted.GetProperty("account_instance").GetString() == "instance-one" &&
            feed.Posted.GetProperty("profile_instance").GetString() == "" && feed.Posted.GetProperty("password").GetString() == "newpass" &&
            feed.Posted.GetProperty("userid").GetInt64() == 9_007_199_254_740_993L,
            "changes only password, preserving 64-bit identity, empty profile generation, note and status");
        feed.Conflict = true;
        Fails(() => Call("soloReset", pass: "newpass", key: player.Key), "stale server generation is not retried");
        Fails(() => Call("soloCreate", "taken", "newpass"), "duplicate or reserved name is actionable");
        feed.Conflict = false;
        var gateway = rows.Single(x => x.Kind == "gateway").Key;
        File.AppendAllText(path, "# external change\n");
        Fails(() => Call("soloReset", pass: "newpass", key: gateway), "concurrent configuration changes are preserved");
        File.WriteAllText(path, yaml);
        valid = false;
        Fails(() => Call("soloReset", pass: "newpass", key: gateway), "replacement admin process cannot inherit authorization");
        valid = true;
        feed.Deny = true;
        Expect(Call("soloReset", pass: "changed", key: gateway).Denied && File.ReadAllText(path) == yaml, "expired admin session cannot change YAML");
        feed.Deny = false;
        feed.Legacy = true;
        Fails(() => Call("soloAccounts"), "missing account generation blocks unsafe resets");
        feed.Legacy = false;
        var next = Call("soloAccounts").Accounts!;
        Fails(() => Call("soloReset", pass: "newpass", key: player.Key), "refresh retires previous row handles");
        const string custom = "湖 # : \"\\abc";
        var applied = Call("soloReset", pass: custom, key: next.Single(x => x.Kind == "gateway").Key);
        Expect(applied.Restart && applied.Account == "player" && !Configuration.HasDefaultPlayer(path) &&
            Configuration.Get(Configuration.Load(path), "gateway", "login_password") == custom &&
            Configuration.Get(Configuration.Load(path), "log", "level") == "info", "fallback password round trips through YAML and needs a restart");
        Fails(() => Call("soloAccounts"), "no further edits on stale services after configuration change");
        api = new(http, path, Verify);
        var admin = Call("soloAccounts").Accounts!.Single(x => x.Kind == "admin");
        Expect(Call("soloReset", pass: "custom-admin", key: admin.Key) is { Restart: true, Account: "" }, "admin is never a player sign-in");
        api = new(http, path, Verify);
        calls = feed.Calls;
        Expect(Call("soloAccounts").Login == "admin" && feed.Calls == calls, "custom admin password must be entered explicitly");
        Expect(Call("soloAdminLogin", "admin", "custom-admin").Accounts?.Length == 3, "administrator can reauthenticate after restart");
        var staged = Combine(temp, "repaired.yaml");
        File.WriteAllText(staged, yaml.Replace("info", "warn"));
        Configuration.PreserveAccounts(path, staged);
        var repaired = Configuration.Load(staged);
        Expect(Configuration.Get(repaired, "gateway", "login_password") == custom &&
            Configuration.Get(repaired, "admin", "password") == "custom-admin" && Configuration.Get(repaired, "log", "level") == "warn",
            "repair preserves local credentials but keeps the fresh server settings");
        File.WriteAllText(path, "gateway:\n  login_password: \"\"\nadmin:\n  username: \"\"\n");
        Expect(Configuration.Accounts(path) is { Player: "", DefaultPlayer: false, DefaultAdmin: true },
            "disabled fallback is not recreated and blank administrator follows server defaults");
        File.WriteAllText(path, "gateway: {}\nadmin: {}\n");
        Expect(Configuration.Accounts(path) is { DefaultPlayer: true, DefaultAdmin: true }, "omitted fields use RF4SS defaults");
    }
}
