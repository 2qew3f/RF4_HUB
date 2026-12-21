namespace Rf4Hub;

public sealed partial class HubSession
{
    private (Vault Vault, TransferRequest Request, string Stamp)? transferPreview;

    private Task<object?>? TrySaveCommand(string action, string id, RequestArguments args, Work work)
    {
        switch (action)
        {
            case "backup":
                return Reply(vault.Backup(id, work));
            case "checkBackup":
                vault.CheckBackup(id, work);
                break;
            case "removeBackup":
                vault.RemoveBackup(id, args.Text("name"));
                break;
            case "removeSnapshot":
                vault.ForgetSnapshot(id);
                break;
            case "transferPlayers":
                transferPreview = null;
                return Reply(vault.TransferPlayers(args.Read<TransferRequest>("transfer"), work));
            case "previewTransfer":
                transferPreview = null;
                var requestPlan = args.Read<TransferRequest>("transfer");
                var transfer = vault.PreviewTransfer(requestPlan, work);
                transferPreview = (vault, requestPlan, transfer.Stamp);
                return Reply(transfer);
            case "applyTransfer":
                if (transferPreview is not { } reviewed || reviewed.Vault != vault || reviewed.Stamp != args.Text("stamp"))
                    throw new HubError("请先重新检查迁移方案。");
                transferPreview = null;
                return Reply(vault.ApplyTransfer(reviewed.Request, reviewed.Stamp, args.Text("confirmation"), work));
            default:
                return null;
        }
        return Reply(true);
    }
}
