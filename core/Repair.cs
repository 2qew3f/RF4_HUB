namespace Rf4Hub;

// Choose and validate a replacement before a backup is taken. Only a second
// tree is built here. The live data, logs and the swap journal belong to Vault.
internal sealed class WorldRepair
{
    private readonly World world;
    private readonly ClientBase replacement;
    private readonly ChangeSet plan;

    internal WorldRepair(World world, ClientBase current, IReadOnlyList<ClientBase> bases, Func<Setup, ChangeSet> checkPlan)
    {
        this.world = world;
        replacement = current.Healthy ? current : bases.FirstOrDefault(x =>
            x.Healthy && x.Build == current.Build && x.Version == current.Version)
            ?? throw new HubError("请先在资料库重新检查客户端基底，或导入相同构建的健康基底。");
        plan = checkPlan(world.Setup with { BaseId = replacement.Id });
    }

    internal (World Changed, string[] Paths) Stage(string stage, string root, WorldDeployment deployment,
        Func<ClientBase, long, BaseDeployment> prepareBase, Work work)
    {
        var setup = plan.Proposed;
        var next = Combine(stage, "new");
        Directory.CreateDirectory(next);
        var game = prepareBase(replacement, plan.Temporary);
        var shared = deployment.StageFiles(next, root, setup, game, work);
        Configuration.PreserveAccounts(Combine(root, "server", "config.yaml"), Combine(next, "server", "config.yaml"));
        if (setup.HasClient) ItemBindings.StageBindings(root, world.Setup, next, setup, work);
        var changed = world with
        {
            Setup = setup,
            Shared = shared,
            Private = game.PrivateBytes(next, shared),
            LastCheck = null,
            Problem = null
        };
        string[] paths = ["client", "client-files.json", "server/bin", "server/config.yaml",
            "server/certs", "server/server_data", .. ServerModLayout.ModSwaps(root, next)];
        return (changed, paths);
    }
}

public sealed partial class Vault
{
    public World Repair(string id, Work work)
    {
        var w = State.World(id);
        EnsureOffline(id);
        if (State.ResourceWorld == id)
            ReturnAssets();
        var repair = new WorldRepair(w, State.Base(w.Setup.BaseId), State.Bases, setup => CheckPlan(setup));
        var root = WorldPath(id);
        var data = Combine(root, "server", "data");
        Disk.NoLinks(data);
        if (HasSave(id))
        {
            // A missing/damaged YAML must not prevent saving the standard DB.
            SaveStandard(w, data, work);
        }
        using var stage = new Stage(this);
        var deployment = new WorldDeployment(PackagesForDeployment());
        var (changed, paths) = repair.Stage(stage.Path, root, deployment, PrepareBase, work);
        var snap = new Snapshot(NewId(), id, w.Name, w.Setup, Now(), "修复前的搭配", SaveStamp(root));
        EnsureOffline(id);
        work.Token.ThrowIfCancellationRequested();
        Swap(stage, snap, paths, () =>
        {
            State.Worlds[State.Worlds.IndexOf(w)] = changed;
            CheckWorld(id, work, false);
            Commit("修复受管文件", w.Name + " · 旧文件：recovery/" + snap.Id, id);
        }, keepOld: true);
        return changed;
    }
}
