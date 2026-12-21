using System.Text.Json;
using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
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
        static void Reject(Action call, string message)
        {
            try { call(); }
            catch (HubError e) when (e.Message == message) { return; }
            throw new Exception("Expected HubError " + message);
        }

        const string changed = "选择已变化，请重新预览。";
        foreach (var action in new[] { "State", "roomUnknown", "pick", "" })
            Reject(() => Call(action, new { }), "此操作不受支持。");
        foreach (var action in new[] { "roomLogin", "roomStatus", "roomCreate", "roomInvite", "roomRevoke", "roomPlay" })
            Reject(() => Call(action, new { }), "请先开启局域网服务。");
        Expect(Call("favoriteList", new { }) is Array { Length: 0 }, "empty favorites are returned as a list");
        Reject(() => Call("joinLan", new { path = game }), "picker denied");
        Reject(() => Call("applyTransfer", new { stamp = "stale" }), "请先重新检查迁移方案。");

        var scan = (ScanResult)Call("scan", new { path = "picked", quick = true, manifest = "" })!;
        var move = new { token = scan.ExtraBackup!.Token };
        Reject(() => Call("moveExtras", move, switched), changed);
        Reject(() => Call("base", new { }, switched), "请先检查目录。");
        Reject(() => Call("scan", new { path = "picked", server = game }), "picker denied");
        Reject(() => Call("moveExtras", move), changed);
        Expect(File.Exists(Combine(game, "winhttp.dll")), "switching libraries or failing a new scan invalidates move authorization");

        var client = vault.State.Bases[0];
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
}
