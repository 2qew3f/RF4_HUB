using System.Text.Json.Nodes;

namespace Rf4Hub;

public sealed partial class Vault
{
    // Rebuild a second tree and exchange only the managed paths. Saved games
    // and the user's server logs stay in their original directories.
    public World Repair(string id, Work work)
    {
        var w = State.World(id);
        EnsureOffline(id);
        if (State.ResourceWorld == id)
            ReturnAssets();
        var b = State.Base(w.Setup.BaseId);
        var replacement = b.Healthy ? b : State.Bases.Find(x => x.Healthy && x.Build == b.Build && x.Version == b.Version)
            ?? throw new HubError("请先在资料库重新检查客户端基底，或导入相同构建的健康基底。");
        var setup = w.Setup with
        {
            BaseId = replacement.Id
        };
        var plan = CheckPlan(setup);
        var root = WorldPath(id);
        var data = Combine(root, "server", "data");
        Disk.NoLinks(data);
        if (HasSave(id))
        {
            // A missing/damaged YAML must not prevent saving the standard DB.
            SaveStandard(w, data, work);
        }
        using var stage = new Stage(this);
        var next = Combine(stage.Path, "new");
        Directory.CreateDirectory(next);
        var shared = PrepareFiles(next, root, setup, plan.Temporary, work);
        if (setup.HasClient) StageBindings(root, w.Setup, next, setup, work);
        var size = Disk.Files(next).Sum(f => new FileInfo(f).Length) - (State.Schema == 1 ? shared : 0);
        var paths = new[]{"client","client-files.json","server/bin","server/config.yaml",
            "server/certs","server/server_data"}.Concat(ModSwaps(root, next)).ToArray();
        var snap = new Snapshot(NewId(), id, w.Name, w.Setup, Now(), "修复前的搭配", SaveStamp(root));
        var changed = w with
        {
            Setup = setup,
            Shared = shared,
            Private = size,
            LastCheck = null,
            Problem = null
        };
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

    private static bool OverrideManifest(Slot slot, ModInfo m) => slot.Settings is { Count: > 0 } || !m.DefaultEnabled;
    private static void UpdateManifest(JsonObject node, Slot slot)
    {
        node["enabled"] = true;
        if (slot.Settings != null)
            foreach (var (key, value) in slot.Settings)
                node["settings"]![key] = value;
    }

    private void ValidateManifest(Package p, Slot slot, string directory)
    {
        string rel = "mod.json";
        var file = Combine(directory, rel);
        var m = p.Mod!;
        Disk.NoLinks(file);
        Require(File.Exists(file) && new FileInfo(file).Length <= 1 << 20, m.Name + " 配置丢失或大小异常，请修复文件。");
        if (m.ClientBundle) rel = BundleRoot(m) + "/" + rel;
        var original = Disk.Child(PackagePath(p.Id), rel);
        var entries = Index("packages", p.Id);
        Require(Disk.Digest(entries) == p.Digest && entries.Single(x => x.Path == rel).Sha256 == Disk.Sha(original),
            m.Name + " 的原始包已发生变化，请重新导入。");
        var expected = Disk.Read<JsonObject>(original);
        if (OverrideManifest(slot, m))
            UpdateManifest(expected, slot);
        Require(JsonNode.DeepEquals(expected, Disk.Read<JsonObject>(file)),
            m.Name + " 的运行清单与选定搭配不同，请修复文件。");
    }
}
