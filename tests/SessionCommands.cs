using System.Text.Json;
using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private sealed class DeferredFeed : HttpMessageHandler
    {
        public TaskCompletionSource<HttpResponseMessage> Response { get; private set; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Response = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return Response.Task.WaitAsync(token);
        }
    }

    private async Task CheckAsyncCommands()
    {
        using var feed = new DeferredFeed();
        using var http = new HttpClient(feed);
        using var vault = new Vault(Combine(temp, "async-commands")) { ServerFeed = http };
        var empty = JsonElement.Parse("{}");
        var probe = new Rf4Hub.NullReplies.HubSession(vault,
            _ => throw new InvalidOperationException("Unexpected picker"), "test", false, "");
        Task<object?> Execute(string action) => probe.Execute(action, empty, new(internet: false));
        var sync = Execute("syncNull");
        Expect(await sync is null && sync.IsCompletedSuccessfully, "syncNull completes successfully with null");
        var deferred = Execute("asyncNull");
        Expect(!deferred.IsCompleted, "asyncNull waits for its reply");
        probe.Pending.SetResult(null);
        Expect(await deferred.WaitAsync(TimeSpan.FromSeconds(5)) is null && deferred.IsCompletedSuccessfully,
            "asyncNull completes successfully with null");
        Reject(() => Execute("unknown").GetAwaiter().GetResult(), "此操作不受支持。");

        var session = new HubSession(vault, p => p, "test", false, "");
        var invalid = session.Execute("settings", empty, new());
        Expect(invalid.IsFaulted && invalid.Exception?.InnerException is KeyNotFoundException,
            "synchronous argument errors fault the returned task");

        using var stop = new CancellationTokenSource();
        var pending = session.Execute("refresh", empty, new(token: stop.Token));
        Expect(!pending.IsCompleted, "refresh waits for the feed");
        stop.Cancel();
        try { await pending.WaitAsync(TimeSpan.FromSeconds(5)); throw new Exception("Expected cancellation"); }
        catch (OperationCanceledException) when (pending.IsCanceled) { }

        var failed = session.Execute("refresh", empty, new());
        var error = new HubError("feed failed");
        feed.Response.SetException(error);
        try { await failed; throw new Exception("Expected the feed error"); }
        catch (HubError e) when (ReferenceEquals(e, error) && failed.IsFaulted) { }

        var retry = session.Execute("refresh", JsonSerializer.SerializeToElement(new { preview = true }), new());
        feed.Response.SetResult(new HttpResponseMessage { Content = new StringContent("[]") });
        Expect(ReferenceEquals(await retry, vault.State.Releases) && vault.State.StableCheckedAt == null,
            "async preview retry returns releases without marking the stable catalog current");
    }

    private static void Reject(Action call, string message)
    {
        try { call(); }
        catch (HubError e) when (e.Message == message) { return; }
        throw new Exception("Expected HubError " + message);
    }

    private void CheckSessionCommands()
    {
        using var requests = new NoRequests();
        using var http = new HttpClient(requests);
        using var vault = new Vault(Combine(temp, "commands")) { ServerFeed = http, FavoriteTestFolder = Combine(temp, "favorites-test") };
        using var other = new Vault(Combine(temp, "commands-other"));
        var basic = Prepare(vault) with { FrameworkId = "" };
        var game = Combine(temp, "picked-game");
        Put(game, "rf4_x64.exe", "fixture");
        Put(game, "package.conf", Vault.GameVersion);
        Put(game, "winhttp.dll", "extra");
        string Pick(string key) => key == "picked" ? game : throw new HubError("picker denied");
        var session = new HubSession(vault, Pick, "test", false, "");
        var switched = new HubSession(other, Pick, "test", false, "");

        object? Call(string action, object args, HubSession? target = null, Work? work = null) =>
            (target ?? session).Execute(action, JsonSerializer.SerializeToElement(args, Disk.Json), work ?? new())
                .GetAwaiter().GetResult();

        const string changed = "选择已变化，请重新预览。";
        foreach (var action in new[] { "State", "roomUnknown", "pick", "" })
            Reject(() => Call(action, new { }), "此操作不受支持。");
        foreach (var action in new[] { "roomLogin", "roomStatus", "roomCreate", "roomInvite", "roomRevoke", "roomPlay" })
            Reject(() => Call(action, new { }), "请先开启局域网服务。");
        foreach (var action in new[] { "soloAccounts", "soloAdminLogin", "soloCreate", "soloReset", "soloRestart" })
            Reject(() => Call(action, new { id = "untrusted", token = "expired" }), "登录请求已失效，请重新启动游戏。");
        Expect(Call("favoriteList", new { }) is Array { Length: 0 }, "empty favorites are returned as a list");
        Reject(() => Call("joinLan", new { path = game }), "picker denied");

        var scan = (ScanResult)Call("scan", new { path = "picked", quick = true, manifest = "" })!;
        var move = new { token = scan.ExtraBackup!.Token };
        Reject(() => Call("moveExtras", move, switched), changed);
        Reject(() => Call("base", new { }, switched), "请先检查目录。");
        Reject(() => Call("scan", new { path = "picked", server = game }), "picker denied");
        Reject(() => Call("moveExtras", move), changed);
        Expect(File.Exists(Combine(game, "winhttp.dll")), "switching libraries or failing a new scan invalidates move authorization");

        var client = vault.State.Bases[0];
        // Both commands reject a missing ID identically. This indexed base can
        // be verified, but its synthetic proof is not eligible for optimization.
        var selection = new { id = client.Id };
        Expect(Call("verifyBase", selection) is ClientBase { Healthy: true } verified && verified.Id == client.Id,
            "verifyBase checks the selected base even without an optimization proof");
        Reject(() => Call("optimize", selection), "此基底需要完整构建核验后才能优化。");
        vault.State.Bases[0] = client with { Channel = Standalone.Channel, Proof = Standalone.Proof };
        var issued = (FirstPlayPlan)Call("firstPlayPlan", new { id = client.Id })!;
        Reject(() => Call("firstPlay", new { token = issued.Token }, switched), changed);
        Reject(() => Call("scan", new { path = game }), "picker denied");
        Reject(() => Call("firstPlay", new { token = issued.Token }), changed);

        var release = ServerFixture(Combine(temp, "commands-stock.zip"));
        vault.State.Releases.Add(release);
        var download = new { tag = release.Tag, sha256 = release.Sha256 };
        Expect(Call("inspectServer", download) is ServerSource { Kind: "missing" }, "server inspection returns a source");
        const string stale = "服务版本已变化，请重新检查。";
        Reject(() => Call("download", download, switched), stale);
        Reject(() => Call("download", download with { sha256 = "changed" }), stale);
        Reject(() => Call("download", download), "本地材料已变化或不完整，请重新检查后确认联网。");
        var prefs = vault.State.Preferences with { LocalResourcesOnly = true };
        Expect(Call("settings", new { prefs }) is true, "settings acknowledges success");
        Reject(() => Call("download", new { download.tag, download.sha256, network = true }),
            "已启用仅使用本地资源。请导入本地包，或在设置中关闭此选项。");
        Expect(requests.Count == 0, "download retries recheck both consent and current preferences");

        var setup = basic with { ServerId = Vault.StockIntent + vault.State.Package(basic.ServerId).Version };
        var create = new { setup, name = "local", cover = 3 };
        Expect(Call("plan", create) is ChangeSet { RequiresNetwork: false }, "installed server needs no download");
        Reject(() => Call("create", create, switched), changed);
        Reject(() => Call("apply", new { id = "different", setup }), changed);
        Reject(() => Call("enqueue", new { setup = setup with { Strict = true } }), changed);
        using var stop = new CancellationTokenSource();
        var progress = new Work(_ => stop.Cancel(), stop.Token);
        try
        {
            Call("create", create, work: progress);
            throw new Exception("Expected cancellation during provisioning");
        }
        catch (OperationCanceledException e) when (e.CancellationToken == stop.Token)
        {
            Expect(stop.IsCancellationRequested && vault.State.Worlds.Count == 0,
                "mismatches preserve the original plan and restricted work forwards progress and cancellation");
        }
        Reject(() => Call("create", create), changed);
        Call("plan", create);
        var world = (World)Call("create", create)!;
        Expect(world.Name == create.name && world.Cover == create.cover && world.Setup.ServerId == basic.ServerId &&
            Call("selectWorld", new { id = world.Id }) is true && Call("measure", new { }) is SpaceUse,
            "replanning succeeds and world and library commands keep their result types");
        Reject(() => Call("create", create), changed);
    }

    private void CheckTransferCommands()
    {
        using var vault = new Vault(Combine(temp, "transfer-commands"));
        var setup = Prepare(vault) with { FrameworkId = "" };
        World WithPlayer(string name, int level)
        {
            var world = vault.Create(name, 0, setup, new());
            var path = Configuration.Db(vault.WorldPath(world.Id));
            File.WriteAllBytes(path, []);
            using var db = new SaveDatabase(path);
            db.Run("CREATE TABLE profile(uid INTEGER, name TEXT, level INTEGER, xp INTEGER, stars INTEGER)");
            db.Run($"INSERT INTO profile VALUES (1, 'player', {level}, 0, 0)");
            db.Run("CREATE TABLE item(uid INTEGER)");
            db.Run("CREATE TABLE skill(uid INTEGER, skill_id INTEGER, points INTEGER)");
            return world;
        }

        var source = WithPlayer("source", 7);
        var target = WithPlayer("target", 1);
        var transfer = new TransferRequest(source.Id, "", target.Id, "sql", "", "1", "1");
        var session = new HubSession(vault, p => p, "test", false, "");
        var second = new HubSession(vault, p => p, "test", false, "");
        object? Call(string action, object args, HubSession? owner = null) =>
            (owner ?? session).Execute(action, JsonSerializer.SerializeToElement(args, Disk.Json), new(internet: false))
                .GetAwaiter().GetResult();
        string Preview() => ((TransferPreview)Call("previewTransfer", new { transfer })!).Stamp;
        const string stale = "请先重新检查迁移方案。";
        var apply = new { stamp = Preview(), confirmation = target.Name };
        Reject(() => Call("applyTransfer", apply, second), stale);
        Reject(() => Call("applyTransfer", apply with { stamp = "changed" }), stale);
        Reject(() => Call("applyTransfer", apply with { confirmation = "wrong" }), "请准确输入要覆盖的目标环境名称。");
        Reject(() => Call("applyTransfer", apply), stale);
        apply = apply with { stamp = Preview() };
        Expect(Call("transferPlayers", new { transfer }) is PlayerPair { Targets: [{ Level: 1 }] },
            "failed confirmation consumes the session preview without changing the target");
        Reject(() => Call("applyTransfer", apply), stale);
        apply = apply with { stamp = Preview() };
        var result = (TransferResult)Call("applyTransfer", apply)!;
        Reject(() => Call("applyTransfer", apply), stale);
        Expect(result.Id == target.Id && result.BackupId != null &&
            Call("transferPlayers", new { transfer }) is PlayerPair { Targets: [{ Level: 7 }] },
            "selecting players invalidates the preview and a new review authorizes exactly one transfer");
    }
}

namespace Rf4Hub.NullReplies
{
    public sealed partial class HubSession
    {
        internal readonly TaskCompletionSource<object?> Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private ValueTask<object?>? TryLibraryCommand(string action, string id, RequestArguments args, Work work) =>
            action switch
            {
                "syncNull" => Reply(null),
                "asyncNull" => ReplyAsync(Pending.Task),
                _ => null
            };
    }
}
