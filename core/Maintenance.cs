namespace Rf4Hub;

public sealed partial class Vault
{
    public void Enqueue(string id, Setup setup)
    {
        var w = State.World(id);
        var plan = CheckPlan(setup, id);
        Require(plan.Client.Count + plan.Server.Count > 0, "没有需要加入队列的改动。");
        Require(!State.Pending.Any(x => x.WorldId == id), "此环境已有等待中的搭配，请先在任务页确认或取消。");
        State.Pending.Add(new(id, Now(), setup));
        Commit("等待应用搭配", w.Name, id);
    }
    public void Dequeue(string id)
    {
        Require(State.Pending.RemoveAll(x => x.WorldId == id) > 0, "此任务已经处理。");
        Commit("取消等待", State.World(id).Name, id);
    }
    public void RemoveWorld(string id, string confirmation, Work work)
    {
        var w = State.World(id);
        Require(w.Name == confirmation, "请准确输入要移除的环境名称。");
        EnsureOffline(id);
        if (State.ResourceWorld == id)
            ReturnAssets();
        if (HasSave(id))
            Backup(id, work);
        else if (Directory.Exists(Combine(WorldPath(id), "server", "data")))
            Require(!Disk.Files(Combine(WorldPath(id), "server", "data")).Any(), "此环境含未识别进度，请先归档并确认存档。");
        var root = WorldPath(id);
        State.Pending.RemoveAll(x => x.WorldId == id);
        State.Worlds.Remove(w);
        State.Snapshots.RemoveAll(s => s.WorldId == id);
        Commit("移除环境", w.Name + " · 保留存档备份");
        Disk.Remove(Root, root);
    }
    public void ReleaseItem(string id)
    {
        Require(!State.AllSetups().Any(s => Library.Uses(s, id)), "仍有环境、备份或快照引用该组件。");
        bool client = State.Bases.Exists(x => x.Id == id);
        var path = Location(client ? "bases" : "packages", id);
        var label = client ? State.Base(id).Version : State.Package(id).Label;
        var unusedAssets = client ? PoolReferences().Where(k => k.Value.All(x => x == id)).Select(k => k.Key).ToArray() : [];
        foreach (var file in unusedAssets)
            Disk.NoLinks(file);
        State.Bases.RemoveAll(x => x.Id == id);
        State.Packages.RemoveAll(x => x.Id == id);
        Commit("移除闲置组件", label);
        Disk.Remove(Root, path);
        foreach (var file in unusedAssets)
            File.Delete(file);
    }
    public void RemoveBackup(string id, string confirmation)
    {
        var record = State.Backups.Single(x => x.Id == id);
        Require(confirmation == record.Name, "请准确输入备份中的环境名称。");
        State.Backups.Remove(record);
        Commit("删除存档备份", record.Name);
        Disk.Remove(Root, Location("saves", id));
    }
    public void ForgetSnapshot(string id)
    {
        Require(State.Snapshots.RemoveAll(x => x.Id == id) == 1, "快照不存在。");
        Commit("移除历史搭配", "当前文件与存档保持不变");
    }
    public void Preferences(Preferences prefs)
    {
        Require(prefs.Theme is "morning" or "cabin" or "bay" or "blossom" or "lake" or "pine" or "dusk", "未知主题。");
        Require(prefs.KeepBackups is 0 or 3 or 5 or 10, "未知备份保留策略。");
        Require(prefs.Language is "" or "zh" or "en" or "fr" or "ru", "未知语言。");
        State.Preferences = prefs with { ThemeSelected = true };
        Commit(); // Instant appearance changes should not displace task history.
    }
    public long DownloadSize() => Disk.Files(Combine(Root, "downloads")).Sum(x => new FileInfo(x).Length);
    public void ClearDownloads()
    {
        foreach (var file in Disk.Files(Combine(Root, "downloads")).ToArray())
        {
            if (GetExtension(file) is ".zip" or ".part")
                File.Delete(file);
        }
        Commit("清理下载缓存", "已安装内容仍然可用");
    }
}
