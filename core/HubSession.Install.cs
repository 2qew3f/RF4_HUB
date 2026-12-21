namespace Rf4Hub;

public sealed partial class HubSession
{
    private (Vault Vault, string Id, ChangeSet Plan)? preview;

    private Task<object?>? TryInstallCommand(string action, string id, RequestArguments args, Work work)
    {
        switch (action)
        {
            case "readPlan":
                return Reply(vault.ResolvePlan(Disk.Read<SharePlan>(Chosen(args.Text("path")), 1048576)));
            case "resolve":
                return Reply(vault.ResolvePlan(args.Read<SharePlan>("profile")));
            case "plan":
                return PreviewInstall(id, args, work);
            case "create":
                return CreateWorld(id, args, work);
            case "enqueue":
                return Enqueue(id, args, work);
            case "dequeue":
                vault.Dequeue(id);
                break;
            case "apply":
                return Apply(id, args, work);
            default:
                return null;
        }
        return Reply(true);
    }

    private async Task<object?> PreviewInstall(string id, RequestArguments args, Work work)
    {
        preview = null;
        var plan = await vault.PreviewInstall(args.Read<Setup>("setup"), id, OptionalPath(args, "componentPath"), work);
        preview = (vault, id, plan);
        return plan;
    }

    private async Task<Setup> ResolveSetup(string id, RequestArguments args, Work work)
    {
        var setup = args.Read<Setup>("setup");
        if (!Vault.NeedsPreparation(setup)) return setup;
        if (preview is not { } p || p.Vault != vault || p.Id != id ||
            JsonSerializer.Serialize(p.Plan.Proposed, Disk.Json) != JsonSerializer.Serialize(setup, Disk.Json))
            throw new HubError("选择已变化，请重新预览。");
        preview = null;
        return await vault.Provision(p.Plan, id, args.Flag("network") && p.Plan.RequiresNetwork ? work : work.LocalOnly());
    }

    private async Task<object?> CreateWorld(string id, RequestArguments args, Work work) =>
        vault.Create(args.Text("name"), args.Read<int>("cover"), await ResolveSetup(id, args, work), work,
            args.Text("clone"), args.Text("restore"), args.Text("external"));

    private async Task<object?> Enqueue(string id, RequestArguments args, Work work)
    {
        vault.Enqueue(id, await ResolveSetup(id, args, work));
        return true;
    }

    private async Task<object?> Apply(string id, RequestArguments args, Work work) =>
        vault.Change(id, await ResolveSetup(id, args, work), work);
}
