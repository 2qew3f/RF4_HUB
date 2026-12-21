namespace Rf4Hub;

public sealed partial class Vault
{
    public void SelectWorld(string id)
    {
        var world = State.World(id);
        Require(!world.Archived, "请先取消归档。");
        if (State.SelectedWorldId == id) return;
        var prior = State.SelectedWorldId;
        State.SelectedWorldId = id;
        try { Commit(); }
        catch { State.SelectedWorldId = prior; throw; }
    }

    public World Create(string name, int cover, Setup setup, Work work, string? cloneSave = null, string? restore = null, string? external = null) =>
        CreateCore(name, cover, setup, work, cloneSave, restore, external);

    private World CreateCore(string name, int cover, Setup setup, Work work, string? cloneSave = null,
        string? restore = null, string? external = null, Action<string>? stagedProgress = null, string? firstPlayRequest = null)
    {
        name = Unique(name);
        var plan = CheckPlan(setup);
        var b = State.Base(setup.BaseId);
        var server = State.Package(setup.ServerId);
        using var stage = new Stage(this);
        var id = NewId();
        var target = WorldPath(id);
        var deployment = new WorldDeployment(PackagesForDeployment());
        var game = PrepareBase(b, plan.Temporary);
        var (shared, size) = deployment.StageNew(stage.Path, target, setup, game, work, StageProgress);
        var world = new World(id, name, Math.Clamp(cover, 0, 6), setup, Now(), Shared: shared, Private: size,
            FirstPlayRequest:firstPlayRequest);
        work.Token.ThrowIfCancellationRequested();
        Directory.Move(stage.Path, target);
        State.Worlds.Add(world);
        var previous = State.SelectedWorldId;
        State.SelectedWorldId = id;
        try { Commit(stagedProgress != null ? "整服迁移到新副本" : !string.IsNullOrEmpty(restore) ? "恢复为新环境" : "创建环境", name, id); }
        catch
        {
            State.SelectedWorldId = previous;
            State.Worlds.Remove(world);
            Directory.Move(target, stage.Path);
            throw;
        }
        return world;

        void StageProgress(string data)
        {
            Require(new[] { cloneSave, restore, external }.Count(x => !string.IsNullOrEmpty(x)) <= 1, "只能选择一个存档来源。");
            if (!string.IsNullOrEmpty(cloneSave))
            {
                Require(cloneSave != id, "存档来源选择无效。");
                var from = State.World(cloneSave);
                Require(State.Base(from.Setup.BaseId).Version == b.Version, "跨游戏版本复制进度需先确认兼容性。");
                Require(State.Package(from.Setup.ServerId).Kind != "enhanced" || server.Kind == "enhanced",
                    "带扩展数据的存档不能直接降级为原版，请使用独立新档。");
                CopyProgress(cloneSave, data, work);
                var removed = Retiring(from.Setup, setup, State.Package);
                if (removed.Length > 0)
                    CheckContentOwners(data, from.Setup.Mods.Where(s => s.Enabled)
                        .Select(s => State.Package(s.PackageId).Mod!).ToArray(), removed, true);
            }
            if (!string.IsNullOrEmpty(restore))
                RestoreProgress(restore, data, setup, work);
            if (!string.IsNullOrEmpty(external))
                ImportProgress(external, data, work);
            stagedProgress?.Invoke(data);
        }
    }

    private BaseDeployment PrepareBase(ClientBase client, long required)
    {
        Disk.Space(Root, required);
        return new(client, State.Schema, Index("bases", client.Id), ReadBaseFile, CheckAsset);
    }

    public World EditWorld(string id, string name, int cover, bool pin, bool archived)
    {
        var w = State.World(id);
        if (archived)
            EnsureOffline(id);
        var item = w with
        {
            Name = CI.Equals(w.Name, name.Trim()) ? Title(name) : Unique(name),
            Cover = Math.Clamp(cover, 0, 6),
            Pinned = pin,
            Archived = archived
        };
        if (pin)
        {
            for (int i = 0; i < State.Worlds.Count; i++)
                if (State.Worlds[i].Id != id)
                    State.Worlds[i] = State.Worlds[i] with
                    {
                        Pinned = false
                    };
        }
        State.Worlds[State.Worlds.IndexOf(w)] = item;
        if (archived && State.SelectedWorldId == id) State.SelectedWorldId = null;
        Commit("更新环境信息", item.Name, id);
        return item;
    }
    public World Change(string id, Setup proposed, Work work, string reason = "更新环境搭配") =>
        ApplySetup(id, proposed, work, reason, null);

    private World ApplySetup(string id, Setup proposed, Work work, string reason, ModReview? review)
    {
        var w = State.World(id);
        EnsureOffline(id);
        var plan = CheckPlan(proposed, id);
        Require(review != null || plan.Client.Count + plan.Server.Count != 0, "当前搭配没有变化。");
        var root = WorldPath(id);
        Disk.Space(Root, plan.Temporary);
        var change = new WorldChange(PackagesForDeployment(), w.Setup, plan, review != null);
        if (change.CheckGateway)
            Require(!ReviewMods(id, work).HasChanges, "后台 MOD 已变化，请先在环境配置中核对。");
        CheckRetirement(id, proposed, State.Package, work);
        if (change.CheckBefore)
            CheckWorld(id, work, false, allowRelocation: true);
        if (change.ProtectSave && HasSave(id))
            Backup(id, work);
        using var stage = new Stage(this);
        var paths = change.Stage(stage.Path, root, work);
        var snap = new Snapshot(NewId(), id, w.Name, w.Setup, Now(), reason, SaveStamp(root));
        var changed = w with
        {
            Setup = proposed,
            LastCheck = null,
            Problem = null
        };
        EnsureOffline(id);
        work.Token.ThrowIfCancellationRequested();
        if (review != null) Require(ReviewMods(id, work).Stamp == review.Stamp, "后台 MOD 已变化，请重新核对。");
        Swap(stage, snap, paths, () =>
        {
            State.Worlds[State.Worlds.IndexOf(w)] = changed;
            if (change.CheckAfter) CheckWorld(id, work, false);
            State.Pending.RemoveAll(p => p.WorldId == id);
            Commit(reason, w.Name, id);
        }, keepOld: review != null);
        return changed;
    }
    public World Undo(string snapshot, Work work)
    {
        var prev = State.Snapshots.Single(x => x.Id == snapshot);
        var plan = CheckPlan(prev.Setup, prev.WorldId);
        if (plan.SaveRisk)
            Require(prev.SaveStamp == SaveStamp(WorldPath(prev.WorldId)), "进度已有变化，请从匹配的存档备份创建副本。");
        return Change(prev.WorldId, prev.Setup, work, "撤销搭配，保留进度");
    }
    public void CheckWorld(string id, Work work, bool deep) => CheckWorld(id, work, deep, allowRelocation: false);
    private void CheckWorld(string id, Work work, bool deep, bool allowRelocation)
    {
        var w = State.World(id);
        var root = WorldPath(id);
        var client = State.Base(w.Setup.BaseId);
        CheckPlan(w.Setup);
        var assets = new WorldAssets(client, State.Schema, State.ResourceWorld == id, ReadBaseFile, CheckAsset);
        var check = new WorldIntegrity(PackagesForInspection(), assets, key => Index("bases", key), LoaderTraces);
        check.Check(w, root, work, deep, allowRelocation);
        if (deep)
        {
            State.Worlds[State.Worlds.IndexOf(w)] = w with
            {
                LastCheck = Now(),
                Problem = null
            };
            Commit("环境完整性检查", w.Name, id);
        }
    }
}
