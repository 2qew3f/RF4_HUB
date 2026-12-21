namespace Rf4Hub;

internal sealed record LocalStamp(string Rel, long Length, long Modified);

// The library resolves an asset's current owner. Deployment never checks out
// pooled resources or attaches external links while preparing an idle world.
internal sealed class BaseDeployment(ClientBase client, int schema, IReadOnlyList<FileRecord> files,
    Func<string, FileRecord, string> readBaseFile, Action<ClientBase, FileRecord, string> checkAsset)
{
    internal long Stage(string folder, Work work)
    {
        var game = Combine(folder, "client");
        long shared = 0, n = 0;
        Require(files.Count == client.Count && files.Sum(x => x.Bytes) == client.Bytes, "基底清单不完整。");
        var stamps = new List<LocalStamp>();
        foreach (var file in files)
        {
            work.Token.ThrowIfCancellationRequested();
            var input = readBaseFile(client.Id, file);
            Disk.NoLinks(input);
            var info = new FileInfo(input);
            Require(info.Exists && info.Length == file.Bytes, "游戏基底有变化，请重新检查：" + file.Path);
            var output = Disk.Child(game, file.Path);
            if (!client.Linked && file.Shared && file.VerifiedWrite != 0 && info.LastWriteTimeUtc.Ticks != file.VerifiedWrite)
                Require(Disk.Transfer(input, null, file.Path, work, "重新检查变化的基底文件").Sha256 == file.Sha256, "共享资源已变化，需重新校验基底。");
            if (file.Shared && schema >= 2)
            {
                checkAsset(client, file, input);
                shared += file.Bytes;
                stamps.Add(new(file.Path, file.Bytes, info.LastWriteTimeUtc.Ticks));
                n += file.Bytes;
                continue;
            }
            if (file.Shared && SharedAssets.Link(input, output))
            {
                shared += file.Bytes;
                work.Report("复用受保护资源", n + file.Bytes, client.Bytes, file.Path);
            }
            else
            {
                if (file.Shared)
                    Disk.Space(folder, file.Bytes);
                var result = Disk.Transfer(input, output, file.Path, work, "部署独立文件", n, client.Bytes);
                Require(result.Sha256 == file.Sha256, "基底校验失败：" + file.Path);
            }
            n += file.Bytes;
            stamps.Add(new(file.Path, file.Bytes, File.GetLastWriteTimeUtc(output).Ticks));
        }
        Disk.Write(Combine(folder, "client-files.json"), stamps);
        return shared;
    }

    internal long PrivateBytes(string folder, long shared) =>
        Disk.Files(folder).Sum(path => new FileInfo(path).Length) - (schema == 1 ? shared : 0);
}
