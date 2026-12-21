namespace Rf4Hub;

public sealed partial class HubSession
{
    private Task<object?>? TryWorldCommand(string action, string id, RequestArguments args, Work work)
    {
        switch (action)
        {
            case "selectWorld":
                vault.SelectWorld(id);
                break;
            case "edit":
                return Reply(vault.EditWorld(id, args.Text("name"), args.Read<int>("cover"),
                    args.Flag("pinned"), args.Flag("archived")));
            case "removeWorld":
                vault.RemoveWorld(id, args.Text("name"), work);
                break;
            case "reviewMods":
                return Reply(vault.ReviewMods(id, work));
            case "reconcileMods":
                return Reply(vault.ReconcileMods(id, args.Text("stamp"), args.Text("mode"), args.Text("key"), work));
            case "undo":
                return Reply(vault.Undo(id, work));
            case "controller":
                return ReplyAsync(vault.Controller(id, work.Token));
            case "retryAdmin":
                return RetryAdmin(id, work.Token);
            case "start":
                vault.SelectWorld(id);
                return Reply(vault.Start(id, work));
            case "stop":
                return Reply(vault.StopEnvironment(id, work));
            case "repair":
                return Reply(vault.Repair(id, work));
            case "verify":
                vault.CheckWorld(id, work, true);
                break;
            default:
                return null;
        }
        return Reply(true);
    }

    private async Task<object?> RetryAdmin(string id, CancellationToken token)
    {
        await vault.RetryAdmin(id, token);
        return true;
    }
}
