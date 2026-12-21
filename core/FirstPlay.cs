namespace Rf4Hub;

// Created from a trusted scan or an existing base only. The UI gets the review
// data but sends back only a token, storage choice, and one-time download consent.
internal record FirstPlayPlan(string Token, string Version, string? BaseId, ServerSource? Server,
    long PrivateBytes, long ServiceBytes, ScanResult? Scan, bool LoginReady, string? Enhanced = null);

public sealed partial class Vault
{
    public static IReadOnlyList<string> GameCandidates(IEnumerable<string> roots)
    {
        var results = new List<string>();
        foreach (var root in roots)
        {
            if (!IsPathFullyQualified(root) || root.StartsWith(@"\\", StringComparison.Ordinal)) continue;
            foreach (var path in new[] { root, Combine(root, "Game"), Combine(root, "rf4game", "Game") })
            {
                try
                {
                    if (!Directory.Exists(path)) continue;
                    var folder = Disk.Input(path);
                    if (results.Contains(folder, CI)) continue;
                    var game = Combine(folder, "rf4_x64.exe");
                    var config = Combine(folder, "package.conf");
                    if (!File.Exists(game) || !File.Exists(config)) continue;
                    Disk.NoLinks(game);
                    Disk.NoLinks(config);
                    results.Add(folder);
                    if (results.Count == 6) return results;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HubError or ArgumentException) { }
            }
        }
        return results;
    }

    internal static string GameFolder(string selected)
    {
        var root = Disk.Input(selected);
        Require(Directory.Exists(root), "请选择客户端目录");
        bool GameAt(string dir) => File.Exists(Combine(dir, "rf4_x64.exe")) && File.Exists(Combine(dir, "package.conf"));
        var child = Combine(root, "Game");
        if (!Directory.Exists(child)) return root;
        Disk.NoLinks(child);
        if (!GameAt(child)) return root;
        Require(!GameAt(root), "找到两个游戏目录，请直接选择要使用的 Game 文件夹。");
        return child;
    }

    internal bool CanStartFresh => State.Worlds.Count == 0 && State.Backups.Count == 0 &&
        State.Pending.Count == 0 && !State.Externals.Any(x => x.Check.Service?.HasData == true);

    internal FirstPlayPlan ReviewFirstPlay(string? baseId, ScanResult? scan, Work work)
    {
        Require(CanStartFresh, "已有游戏或进度，请先确认要继续的游戏。");
        var game = string.IsNullOrEmpty(baseId) ? null : State.Base(baseId);
        if (game != null)
        {
            Require(game is { Healthy:true, Channel:Standalone.Channel, Proof:Standalone.Proof }, "请先检查目录。");
            scan = null;
        }
        else
        {
            Require(scan is { Verdict:"package", Reference:Standalone.Channel, Service:null, WithBackup:false },
                "请先检查目录。");
            game = State.Bases.Find(b => b.Healthy && b.Build == scan.Build && b.Version == scan.Version);
            if (game != null)
            {
                Require(game is { Channel:Standalone.Channel, Proof:Standalone.Proof } &&
                    (!game.Linked || CI.Equals(game.Source, scan.Directory)), "请先重新定位原游戏。");
                scan = null;
            }
        }
        var version = game?.Version ?? scan!.Version;
        if (BundleError != null) throw new HubError(BundleError);
        if (BundleServer is {} supplied)
        {
            Require(supplied.GameVersion == version, "整合包与游戏版本不一致，请选择匹配的游戏目录。");
            var source = CheckServer(supplied, work);
            Require(source.Local, BrokenDistribution);
            long needed = 3 * supplied.Bytes;
            if (BundleRevision?.Release is {} release)
            {
                Require(BundleFiles(release).All(item => Assets.Verified(item.File, work)), BrokenDistribution);
                needed += (1280L << 20) + 3 * (release.Client.Bytes + release.Server!.Bytes + release.Interop!.Bytes);
            }
            var space = game != null ? game.Bytes - game.SharedBytes : scan!.Bytes - scan.LinkableBytes;
            return new(NewId(), version, game?.Id, source, space, needed, scan, UnifiedEntry.LoginReady(),
                BundleRevision?.Release?.Tag);
        }
        var installed = State.Packages.Where(x => x.Kind == "server" && x.GameVersion == version && !PreviewTag(x.Version))
            .OrderByDescending(p => System.Version.TryParse(p.Version.TrimStart('v'), out var v) ? v : null).FirstOrDefault();
        ServerSource? server = null;
        if (installed != null)
            server = new(installed.Version, "installed", installed.Digest, installed.Bytes, PackageId:installed.Id);
        else
        {
            // Prefer a reviewed stable build for new downloads. A verified local
            // copy still wins, and existing worlds never change their server.
            var recommended = Disk.Read<List<ServerRelease>>(Combine(Catalog, "servers", "stable.json"))
                .FirstOrDefault(r => r.GameVersion == version);
            var choices = State.Releases.Where(x => x.GameVersion == version && !PreviewTag(x.Tag))
                .OrderByDescending(x => recommended != null && (x.Sha256 == recommended.Sha256 ||
                    x.Standalone?.Sha256 == recommended.Sha256));
            foreach (var release in choices)
            {
                var candidate = CheckServer(release, work);
                server ??= candidate;
                if (candidate.Local) { server = candidate; break; }
            }
        }
        var bytes = game != null ? game.Bytes - game.SharedBytes : scan!.Bytes - scan.LinkableBytes;
        return new(NewId(), version, game?.Id, server, bytes, installed?.Bytes ?? 3 * (server?.Bytes ?? 0),
            scan, UnifiedEntry.LoginReady());
    }

    internal async Task<World> PrepareFirstPlay(FirstPlayPlan plan, string name, bool linked, Work work)
    {
        if (State.Worlds.Find(w => w.FirstPlayRequest == plan.Token) is {} previous)
        {
            Require(!previous.Archived, "请先取消归档。");
            return previous;
        }
        Require(CanStartFresh, "已有游戏或进度，请先确认要继续的游戏。");
        var source = plan.Server ?? throw new HubError("缺少匹配的纯净版服务端，请刷新版本或导入完整包。");
        Require(source.Kind != "invalid", "本地服务包校验失败。请选择匹配的原始 ZIP 或明确选择重新下载。");
        if (!source.Local) work.RequireInternet();
        work.Token.ThrowIfCancellationRequested();
        // Commit the verified base separately so a cancelled download or failed
        // create can resume from it, including after a complete restart.
        ClientBase game;
        if (plan.BaseId != null) game = State.Base(plan.BaseId);
        else
        {
            var scan = plan.Scan ?? throw new HubError("请先检查目录。");
            game = State.Bases.Find(b => b.Healthy && b.Build == scan.Build && b.Version == scan.Version &&
                CI.Equals(b.Source, scan.Directory) && b.Linked == linked) ?? ImportBase(scan, work, linked);
        }
        Require(game.Healthy && game.Channel == Standalone.Channel && game.Proof == Standalone.Proof &&
            game.Version == plan.Version, "请重新检查目录。");
        var region = GameRegions.ForLanguage(string.IsNullOrWhiteSpace(State.Preferences.Language)
            ? System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
            : State.Preferences.Language);
        if (plan.Enhanced != null)
        {
            Require(BundleRevision is {} && BundleRevision.Release?.Tag == plan.Enhanced &&
                source.Tag == BundleServer?.Tag && source.Local, BrokenDistribution);
            var revision = BundleRevision.Commit;
            var intent = new Setup(game.Id, ServerIntent, ClientIntent, region, "info", [],
                ClientRevision:revision, ServerRevision:revision, StockTag:source.Tag);
            var local = work.LocalOnly();
            var review = await PreviewInstall(intent, null, null, local);
            Require(!review.RequiresNetwork && review.Blocks.Count == 0 &&
                review.Steps?.All(x => !x.BuildOnline && x.Key != "tool") == true, BrokenDistribution);
            var ready = await Provision(review, null, local);
            return CreateCore(name, 3, ready, local, firstPlayRequest:plan.Token);
        }
        Package service;
        if (source.PackageId != null)
        {
            service = State.Package(source.PackageId);
            Require(BundleServer?.Tag == source.Tag ? service.Version == source.Tag && service.Host == BundleServer.Host :
                service.Digest == source.Sha256, "服务版本已变化，请重新检查。");
        }
        else service = await InstallServer(source, work);
        Require(service.Kind == "server" && service.GameVersion == game.Version && service.Version == source.Tag,
            "服务版本已变化，请重新检查。");
        var setup = new Setup(game.Id, service.Id, "", region, "info", []);
        work.Token.ThrowIfCancellationRequested();
        return CreateCore(name, 3, setup, work, firstPlayRequest:plan.Token);
    }
}
