namespace Rf4Hub;

public sealed partial class HubSession
{
    private ServerSource? serverCheck;
    private InstallStep? clientPreview;

    private Task<object?>? TryComponentCommand(string action, string id, RequestArguments args, Work work)
    {
        switch (action)
        {
            case "refresh":
                return ReplyAsync(vault.Releases(work, args.Flag("preview")));
            case "community":
                return ReplyAsync(vault.RefreshCommunity(work));
            case "modAssets":
                return ReplyAsync(vault.FindModAssets(id, work));
            case "acquireMod":
                return ReplyAsync(vault.AcquireMod(id, args.Read<Vault.ModAsset>("asset"), work));
            case "mod":
                return Reply(vault.ImportMod(Chosen(args.Text("path")), work));
            case "inspectServer":
                serverCheck = null;
                var release = vault.State.Releases.Single(r => r.Tag == args.Text("tag"));
                serverCheck = vault.CheckServer(release, work.LocalOnly());
                return Reply(serverCheck);
            case "download":
                if (serverCheck is not { } checkedServer || checkedServer.Tag != args.Text("tag") ||
                    checkedServer.Sha256 != args.Text("sha256")) throw new HubError("服务版本已变化，请重新检查。");
                if (checkedServer.Kind == "invalid" && args.Flag("network"))
                    checkedServer = checkedServer with { Kind = "missing" };
                return ReplyAsync(vault.InstallServer(checkedServer, args.Flag("network") ? work : work.LocalOnly()));
            case "server":
                return Reply(vault.ImportServer(Chosen(args.Text("path")), work));
            case "autoFramework":
                return Reply(vault.PrepareClient(work));
            case "framework":
                return Reply(vault.ImportFramework(Chosen(args.Text("path")), work));
            case "revisions":
                return ReplyAsync(vault.Discover(work, args.Int32("page"), sources: args.Flag("sources")));
            case "reviewClient":
                clientPreview = null;
                clientPreview = vault.ReviewClient(args.Text("revision"), OptionalPath(args, "path"), work);
                return Reply(clientPreview);
            case "buildClient":
                return BuildClient(args, work);
            case "buildServer":
                return ReplyAsync(vault.PrepareServer(args.Text("revision"), work));
            case "build":
                return ReplyAsync(vault.BuildEnhanced(id, OptionalPath(args, "go"), work));
            default:
                return null;
        }
    }

    private async Task<object?> BuildClient(RequestArguments args, Work work)
    {
        var revision = args.Text("revision");
        if (revision == "") throw new HubError("请重新预览。");
        if (!vault.Builds().Any(r => r.Commit == revision && r.Release != null))
            return await vault.BuildClient(revision, OptionalPath(args, "path"), work);

        if (clientPreview is not { } client || client.Revision?.Commit != revision)
            throw new HubError("请重新预览。");
        var installed = await vault.InstallClient(client, args.Flag("network") && client.Bytes > 0 ? work : work.LocalOnly());
        clientPreview = null;
        return installed;
    }
}
