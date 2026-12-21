namespace Rf4Hub;

// All previews and scan handles belong to one library session. The host supplies
// the system picker capability, never a generic filesystem command.
public sealed class HubSession(Vault vault, Func<string, string> Chosen, string? version, bool portable, string beside,
    Action<string, ExtraBackupPlan, Work>? elevateBackup = null)
{
    private ScanResult? lastScan;
    private ScanResult Remember(ScanResult result) =>
        lastScan = result with { ExtraBackup = Vault.PlanExtraBackup(result) };
    private ServerSource? serverCheck;
    private FirstPlayPlan? firstPlay;
    private (Vault Vault,string Id,ChangeSet Plan)? preview;
    private InstallStep? clientPreview;
    private (Vault Vault, TransferRequest Request, string Stamp)? transferPreview;
    public object Model(bool withThemes = true)
    {
        var db = vault.State;
        var current = vault.Runtime();
        var saveIds = db.Worlds.Where(x => vault.HasSave(x.Id)).Select(x => x.Id).ToArray();
        return new
        {
            db,
            systemLanguage = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
            root = vault.Root,
            bundledMods = vault.BundledMods(),
            localClient = vault.HasLocalClient(),
            portable,
            beside,
            reserve = Disk.ReserveBytes,
            ofcm = new
            {
                api = Vault.Fallback.Api, supportedApis = new[] { Vault.OfcmVersion, Vault.WaterApi }, stock = Vault.EnhancedSourceVersion, buildSpace = Vault.BuildSpace,
                simulatorPin = Vault.SimulatorPin, frameworkPin = Vault.FrameworkPin,
                needsCatalog = vault.NeedsCatalog,
                builds = vault.Builds().Select(r=>new {
                    r.Commit,r.Date,r.Title,r.Stock,r.Simulator,r.Api,r.Game,r.Go,r.ServerVersion,r.Release,r.Compatibility,r.Host,
                    resourceTags=vault.ResourceTags(r).ToArray(),
                    clientReady=vault.Built("framework",r) != null, serverReady=vault.Built("enhanced",r) != null,
                    clientAvailable=vault.CanPrepare(r,true), serverAvailable=vault.CanPrepare(r,false)
                }).ToArray(),
                compatibleBuilds = vault.Builds().Select(r => vault.Built("enhanced",r)?.Id).OfType<string>().ToArray()
            },
            available = new DriveInfo(Path.GetPathRoot(vault.Root)!).AvailableFreeSpace,
            current,
            entry = new
            {
                name = "RF4 Hub",
                managesServices = true,
                managesLogin = true,
                loginReady = UnifiedEntry.LoginReady(),
                canStartFresh = vault.CanStartFresh,
                onlineModes = new[] { "local", "lan" },
                compatibility = "RF4 Hub Compatibility",
            },
            controls = EnvironmentActions.For(db, current),
            appearance = Appearance.Current,
            themeBundles = withThemes ? ThemeBundle.BuiltIn.Value : null,
            saveIds,
            modDrift = db.Worlds.Where(vault.HasModDrift).Select(w => w.Id).ToArray(),
            diagnostics = db.Worlds.ToDictionary(w => w.Id, w => vault.Diagnostics(w.Id)),
            downloadSize = vault.DownloadSize(),
            serverSources = db.Releases.Select(r => vault.CheckServer(r)).ToArray(),
            partials = db.Releases.Select(r => new { r.Tag, r.Bytes, received = vault.PartialSize(r) }).Where(x => x.received > 0).ToArray(),
            version
        };
    }

    public async Task<object?> Execute(string action, JsonElement a, Work work)
    {
        if (vault.State.Preferences.LocalResourcesOnly) work = work.RestrictResources();
        var args = new RequestArguments(a);
        string id = args.Text("id");
        string? optional(string key) => args.Text(key).Length > 0 ? Chosen(args.Text(key)) : null;
        async Task<Setup> Resolved()
        {
            var setup=args.Read<Setup>("setup");
            if (!Vault.NeedsPreparation(setup)) return setup;
            if (preview is not {} p || p.Vault!=vault || p.Id!=id ||
                JsonSerializer.Serialize(p.Plan.Proposed,Disk.Json)!=JsonSerializer.Serialize(setup,Disk.Json))
                throw new HubError("选择已变化，请重新预览。");
            preview = null;
            return await vault.Provision(p.Plan,id,args.Flag("network") && p.Plan.RequiresNetwork ? work : work.LocalOnly());
        }
        switch (action)
        {
            case "state":
                return Model(!args.Flag("themesLoaded"));
            case "selectWorld":
                vault.SelectWorld(id);
                break;
            case "reviewMods":
                return vault.ReviewMods(id, work);
            case "reconcileMods":
                return vault.ReconcileMods(id, args.Text("stamp"), args.Text("mode"), args.Text("key"), work);
            case "controller":
                return await vault.Controller(id, work.Token);
            case "scan":
                firstPlay = null;
                lastScan = null;
                var folder = optional("path") ?? "";
                if (args.Flag("quick")) folder = Vault.GameFolder(folder);
                return Remember(vault.Scan(folder, args.Flag("backup"), optional("manifest"), work, optional("server")));
            case "moveExtras":
                firstPlay = null;
                if (lastScan?.ExtraBackup is not { } backupPlan || args.Text("token") != backupPlan.Token)
                    throw new HubError("选择已变化，请重新预览。");
                var confirmed = lastScan;
                lastScan = null;
                return lastScan = vault.MoveExtras(confirmed, work, elevateBackup);
            case "firstPlayPlan":
                firstPlay = null;
                return firstPlay = vault.ReviewFirstPlay(id, lastScan, work.LocalOnly());
            case "firstPlay":
                if (firstPlay is not {} accepted || accepted.Token != args.Text("token"))
                    throw new HubError("选择已变化，请重新预览。");
                UnifiedEntry.CheckLogin();
                Require(!vault.Runtime().Busy, "请先关闭当前环境或游戏。");
                return await vault.PrepareFirstPlay(accepted, args.Text("name", "我的单机"), args.Flag("linked"),
                    args.Flag("network") && accepted.Server?.Local == false ? work : work.LocalOnly());
            case "rescan":
                firstPlay = null;
                var from = vault.State.Externals.Single(x => x.Id == id).Check;
                lastScan = null;
                return Remember(vault.Scan(from.Directory, from.WithBackup, from.Depot, work, from.RootServer));
            case "register":
                return vault.Register((lastScan ?? throw new HubError("请重新检查目录。")) with { ExtraBackup = null }, args.Text("name"));
            case "base":
                return vault.ImportBase(lastScan ?? throw new HubError("请先检查目录。"), work, args.Flag("linked"));
            case "changeStorage":
                return vault.ChangeStorage(id, args.Flag("linked"), optional("path"), work);
            case "relink":
                return vault.Relink(id, Chosen(args.Text("path")), work);
            case "relinkScan":
                var scan = lastScan ?? throw new HubError("请先检查目录。");
                Require(scan.Verdict == "package" && scan.Build == vault.State.Base(id).Build, "请重新检查目录。");
                return vault.Relink(id, scan.Directory, work);
            case "forget":
                vault.Forget(id);
                break;
            case "verifyBase":
                return vault.VerifyBase(id, work);
            case "optimize":
                return vault.Optimize(id, work);
            case "refresh":
                return await vault.Releases(work, args.Flag("preview"));
            case "modAssets":
                return await vault.FindModAssets(id, work);
            case "acquireMod":
                return await vault.AcquireMod(id, args.Read<Vault.ModAsset>("asset"), work);
            case "community":
                return await vault.RefreshCommunity(work);
            case "inspectServer":
                serverCheck = null;
                var release = vault.State.Releases.Single(r => r.Tag == args.Text("tag"));
                return serverCheck = vault.CheckServer(release, work.LocalOnly());
            case "download":
                if (serverCheck is not {} checkedServer || checkedServer.Tag != args.Text("tag") ||
                    checkedServer.Sha256 != args.Text("sha256")) throw new HubError("服务版本已变化，请重新检查。");
                if (checkedServer.Kind == "invalid" && args.Flag("network"))
                    checkedServer = checkedServer with { Kind = "missing" };
                return await vault.InstallServer(checkedServer, args.Flag("network") ? work : work.LocalOnly());
            case "server":
                return vault.ImportServer(Chosen(args.Text("path")), work);
            case "autoFramework":
                return vault.PrepareClient(work);
            case "framework":
                return vault.ImportFramework(Chosen(args.Text("path")), work);
            case "mod":
                return vault.ImportMod(Chosen(args.Text("path")), work);
            case "revisions":
                return await vault.Discover(work, a.GetProperty("page").GetInt32(), sources:args.Flag("sources"));
            case "reviewClient":
                clientPreview = null;
                return clientPreview = vault.ReviewClient(args.Text("revision"), optional("path"), work);
            case "buildClient":
                if (args.Text("revision") == "") throw new HubError("请重新预览。");
                if (vault.Builds().Any(r => r.Commit == args.Text("revision") && r.Release != null))
                {
                    if (clientPreview is not {} client || client.Revision?.Commit != args.Text("revision"))
                        throw new HubError("请重新预览。");
                    var installed = await vault.InstallClient(client, args.Flag("network") && client.Bytes > 0 ? work : work.LocalOnly());
                    clientPreview = null;
                    return installed;
                }
                return await vault.BuildClient(args.Text("revision"), optional("path"), work);
            case "buildServer":
                return await vault.PrepareServer(args.Text("revision"),work);
            case "build":
                return await vault.BuildEnhanced(id, optional("go"), work);
            case "readPlan":
                return vault.ResolvePlan(Disk.Read<SharePlan>(Chosen(args.Text("path")), 1048576));
            case "resolve":
                return vault.ResolvePlan(args.Read<SharePlan>("profile"));
            case "plan":
                preview=null;
                var plan=await vault.PreviewInstall(args.Read<Setup>("setup"),id,optional("componentPath"),work);
                preview=(vault,id,plan);
                return plan;
            case "transferPlayers":
                transferPreview = null;
                return vault.TransferPlayers(args.Read<TransferRequest>("transfer"), work);
            case "previewTransfer":
                transferPreview = null;
                var requestPlan = args.Read<TransferRequest>("transfer");
                var transfer = vault.PreviewTransfer(requestPlan, work);
                transferPreview = (vault, requestPlan, transfer.Stamp);
                return transfer;
            case "applyTransfer":
                if (transferPreview is not { } reviewed || reviewed.Vault != vault || reviewed.Stamp != args.Text("stamp"))
                    throw new HubError("请先重新检查迁移方案。");
                transferPreview = null;
                return vault.ApplyTransfer(reviewed.Request, reviewed.Stamp, args.Text("confirmation"), work);
            case "create":
                return vault.Create(args.Text("name"), args.Read<int>("cover"), await Resolved(), work,
                args.Text("clone"), args.Text("restore"), args.Text("external"));
            case "edit":
                return vault.EditWorld(id, args.Text("name"), args.Read<int>("cover"), args.Flag("pinned"), args.Flag("archived"));
            case "enqueue":
                vault.Enqueue(id, await Resolved());
                break;
            case "dequeue":
                vault.Dequeue(id);
                break;
            case "apply":
                return vault.Change(id, await Resolved(), work);
            case "undo":
                return vault.Undo(id, work);
            case "roomLogin": case "roomStatus": case "roomCreate": case "roomInvite": case "roomRevoke": case "roomPlay":
                return await vault.Room(id,action,args.Text("user"),args.Text("password"),args.Text("endpoint"),work);
            case "retryAdmin":
                await vault.RetryAdmin(id,work.Token);
                break;
            case "favoriteList":
                return vault.FavoriteList();
            case "favoriteSave":
                return vault.SaveFavorite(args.Text("favoriteId"), args.Text("name"), args.Text("world"), args.Text("server"),
                    args.Text("key"), args.Text("account"), args.Text("password"), args.Flag("clear"));
            case "favoriteDelete":
                vault.DeleteFavorite(args.Text("favoriteId"));
                break;
            case "favoriteReset":
                Disk.NoLinks(vault.FavoritePath);
                File.Delete(vault.FavoritePath);
                break;
            case "favoriteUse":
            case "joinLan":
                return vault.JoinGuest(Chosen(args.Text("path")), action == "favoriteUse" ? args.Text("favoriteId") : "",
                    action == "joinLan" ? args.Text("invitation") : "", work);
            case "playerLogin":
                return vault.SubmitPlayer(args.Text("token"), args.Text("account"), args.Text("password"), args.Flag("remember"), work);
            case "restoreConnection":
                vault.RestoreConnection(work);
                break;
            case "lanInvitations":
                return vault.LanInvitations(id);
            case "hostLan":
                vault.SelectWorld(id);
                return vault.StartEnvironment(id, work, false, hostLan: true);
            case "login":
                vault.SelectWorld(id);
                return vault.Login(id, work);
            case "stop":
                return vault.StopEnvironment(id, work);
            case "start":
                vault.SelectWorld(id);
                return vault.Start(id, work);
            case "repair":
                return vault.Repair(id, work);
            case "verify":
                vault.CheckWorld(id, work, true);
                break;
            case "backup":
                return vault.Backup(id, work);
            case "checkBackup":
                vault.CheckBackup(id, work);
                break;
            case "removeWorld":
                vault.RemoveWorld(id, args.Text("name"), work);
                break;
            case "removeBackup":
                vault.RemoveBackup(id, args.Text("name"));
                break;
            case "removeSnapshot":
                vault.ForgetSnapshot(id);
                break;
            case "release":
                vault.ReleaseItem(id);
                break;
            case "settings":
                vault.Preferences(args.Read<Preferences>("prefs"));
                break;
            case "compactAssets":
                vault.CompactAssets();
                return vault.MeasureSpace(work);
            case "measure":
                return vault.MeasureSpace(work);
            case "clear":
                vault.ClearDownloads();
                break;
            default:
                throw new HubError("此操作不受支持。");
        }
        return true;
    }
}
