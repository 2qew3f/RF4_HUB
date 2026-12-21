namespace Rf4Hub;

public sealed partial class HubSession
{
    private Task<object?>? TryLibraryCommand(string action, string id, RequestArguments args, Work work)
    {
        switch (action)
        {
            case "state":
                return Reply(Model(!args.Flag("themesLoaded")));
            case "changeStorage":
                return Reply(vault.ChangeStorage(id, args.Flag("linked"), OptionalPath(args, "path"), work));
            case "relink":
                return Reply(vault.Relink(id, Chosen(args.Text("path")), work));
            case "forget":
                vault.Forget(id);
                break;
            case "verifyBase":
                return Reply(vault.VerifyBase(id, work));
            case "optimize":
                return Reply(vault.Optimize(id, work));
            case "release":
                vault.ReleaseItem(id);
                break;
            case "settings":
                vault.Preferences(args.Read<Preferences>("prefs"));
                break;
            case "compactAssets":
                vault.CompactAssets();
                return Reply(vault.MeasureSpace(work));
            case "measure":
                return Reply(vault.MeasureSpace(work));
            case "clear":
                vault.ClearDownloads();
                break;
            default:
                return null;
        }
        return Reply(true);
    }
}
