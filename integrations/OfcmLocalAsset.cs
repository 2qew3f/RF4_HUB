namespace Rf4Hub;

public sealed record LocalOfcmAsset(string Tag, string Kind, string Name);

public sealed partial class Vault
{
    public LocalOfcmAsset ImportOfcmAsset(string path, Work work)
    {
        path = Disk.Input(path);
        var info = new FileInfo(path);
        Require(info.Exists && info.Length is > 0 and <= 268435456, "请选择有效的 OFCM 发布组件 ZIP。");
        var size = info.Length;
        var sha = Disk.Sha(path);
        LocalOfcmAsset? found = null;
        OfcmFile? file = null;
        var releases = State.Revisions
            .Prepend(PreviewBaseline)
            .Concat(BundleRevision is { } bundle ? [bundle] : [])
            .Select(revision => revision.Release)
            .Where(release => release != null)
            .Select(release => release!)
            .DistinctBy(release => release.Tag);
        foreach (var release in releases)
        {
            work.Token.ThrowIfCancellationRequested();
            foreach (var (kind, name, item) in new (string Kind, string Name, OfcmFile? File)[]
            {
                ("客户端", OfcmRelease.Player, release.Client),
                ("服务端补丁", OfcmRelease.Patch, release.Overlay),
                ("服务端", OfcmRelease.ServerBinary, release.Server),
                ("互操作组件", OfcmRelease.InteropName, release.Interop)
            })
            {
                if (item is null || item.Bytes != size || !CI.Equals(item.Sha256, sha)) continue;
                found = new(release.Tag, kind, name);
                file = item;
                break;
            }
            if (found != null) break;
        }
        Require(found != null && file != null,
            "未在当前 OFCM 版本目录中找到匹配的发布组件。请先刷新版本列表。");
        var target = Assets.ReleasePath(file);
        Disk.NoLinks(target);
        if (!File.Exists(target) || new FileInfo(target).Length != file.Bytes || !CI.Equals(Disk.Sha(target), file.Sha256))
        {
            var temp = target + "." + NewId() + ".tmp";
            try
            {
                var record = Disk.Transfer(path, temp, found.Name, work, "缓存 OFCM 发布组件");
                Require(record.Bytes == file.Bytes && CI.Equals(record.Sha256, file.Sha256),
                    "OFCM 发布组件摘要不符。");
                File.Move(temp, target, true);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
        return found;
    }
}
