namespace Rf4Hub;

public sealed partial class HubSession
{
    private ScanResult? lastScan;
    private FirstPlayPlan? firstPlay;

    private ScanResult Remember(ScanResult result) =>
        lastScan = result with { ExtraBackup = Vault.PlanExtraBackup(result) };

    private Task<object?>? TryScanCommand(string action, string id, RequestArguments args, Work work)
    {
        switch (action)
        {
            case "scan":
                firstPlay = null;
                lastScan = null;
                var folder = OptionalPath(args, "path") ?? "";
                if (args.Flag("quick")) folder = Vault.GameFolder(folder);
                return Reply(Remember(vault.Scan(folder, args.Flag("backup"), OptionalPath(args, "manifest"),
                    work, OptionalPath(args, "server"))));
            case "rescan":
                firstPlay = null;
                var from = vault.State.Externals.Single(x => x.Id == id).Check;
                lastScan = null;
                return Reply(Remember(vault.Scan(from.Directory, from.WithBackup, from.Depot, work, from.RootServer)));
            case "moveExtras":
                firstPlay = null;
                if (lastScan?.ExtraBackup is not { } backupPlan || args.Text("token") != backupPlan.Token)
                    throw new HubError("选择已变化，请重新预览。");
                var confirmed = lastScan;
                lastScan = null;
                lastScan = vault.MoveExtras(confirmed, work, elevateBackup);
                return Reply(lastScan);
            case "firstPlayPlan":
                firstPlay = null;
                firstPlay = vault.ReviewFirstPlay(id, lastScan, work.LocalOnly());
                return Reply(firstPlay);
            case "firstPlay":
                if (firstPlay is not { } accepted || accepted.Token != args.Text("token"))
                    throw new HubError("选择已变化，请重新预览。");
                UnifiedEntry.CheckLogin();
                Require(!vault.Runtime().Busy, "请先关闭当前环境或游戏。");
                return ReplyAsync(vault.PrepareFirstPlay(accepted, args.Text("name", "我的单机"), args.Flag("linked"),
                    args.Flag("network") && accepted.Server?.Local == false ? work : work.LocalOnly()));
            case "register":
                var registration = lastScan ?? throw new HubError("请重新检查目录。");
                return Reply(vault.Register(registration with { ExtraBackup = null }, args.Text("name")));
            case "base":
                return Reply(vault.ImportBase(lastScan ?? throw new HubError("请先检查目录。"), work, args.Flag("linked")));
            case "relinkScan":
                var scan = lastScan ?? throw new HubError("请先检查目录。");
                Require(scan.Verdict == "package" && scan.Build == vault.State.Base(id).Build, "请重新检查目录。");
                return Reply(vault.Relink(id, scan.Directory, work));
            default:
                return null;
        }
    }
}
