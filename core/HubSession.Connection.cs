namespace Rf4Hub;

public sealed partial class HubSession
{
    private ValueTask<object?>? TryConnectionCommand(string action, string id, RequestArguments args, Work work)
    {
        switch (action)
        {
            case "roomLogin": case "roomStatus": case "roomCreate":
            case "roomInvite": case "roomRevoke": case "roomPlay":
                return ReplyAsync(vault.Room(id, action, args.Text("user"), args.Text("password"), args.Text("endpoint"), work));
            case "favoriteList": return Reply(vault.FavoriteList());
            case "favoriteSave":
                return Reply(vault.SaveFavorite(args.Text("favoriteId"), args.Text("name"), args.Text("world"), args.Text("server"),
                    args.Text("key"), args.Text("account"), args.Text("password"), args.Flag("clear")));
            case "favoriteDelete": vault.DeleteFavorite(args.Text("favoriteId")); break;
            case "favoriteReset":
                Disk.NoLinks(vault.FavoritePath);
                File.Delete(vault.FavoritePath);
                break;
            case "favoriteUse":
            case "joinLan":
                return Reply(vault.JoinGuest(Chosen(args.Text("path")), action == "favoriteUse" ? args.Text("favoriteId") : "",
                    action == "joinLan" ? args.Text("invitation") : "", work));
            case "soloAccounts": case "soloAdminLogin": case "soloCreate": case "soloReset":
                return ReplyAsync(vault.ManageSolo(id, args.Text("token"), action, args.Text("account"),
                    args.Text("password"), args.Text("target"), work));
            case "soloPrompt": return Reply(vault.OpenSolo(id, work));
            case "soloRestart": return Reply(vault.RestartSolo(id, args.Text("token"), work));
            case "playerLogin":
                return Reply(vault.SubmitPlayer(args.Text("token"), args.Text("account"), args.Text("password"),
                    args.Flag("remember"), work));
            case "restoreConnection": vault.RestoreConnection(work); break;
            case "lanInvitations": return Reply(vault.LanInvitations(id));
            case "hostLan":
                vault.SelectWorld(id);
                return Reply(vault.StartEnvironment(id, work, false, hostLan: true));
            case "login":
                vault.SelectWorld(id);
                return Reply(vault.Login(id, work));
            default:
                return null;
        }
        return Reply(true);
    }
}
