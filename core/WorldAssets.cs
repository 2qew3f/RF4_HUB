namespace Rf4Hub;

// One base, for one check. A shared path may be at home, loaned to another
// world, or an alias of an external source. Verification never takes ownership.
internal sealed class WorldAssets(ClientBase clientBase, int schema, bool ownsAssets,
    Func<string, FileRecord, string> readBaseFile, Action<ClientBase, FileRecord, string> checkAsset)
{
    internal bool IsShared(World world, FileRecord entry) => entry.Shared && schema >= 2 && world.Shared > 0;

    internal string Resolve(World world, string client, FileRecord entry) =>
        IsShared(world, entry) ? readBaseFile(clientBase.Id, entry) : Disk.Child(client, entry.Path);

    internal void CheckLayout(World world, string client, IReadOnlyList<FileRecord> gameFiles, Work work)
    {
        if (!OperatingSystem.IsWindows() || world.Shared <= 0) return;
        foreach (var entry in gameFiles.Where(f => f.Shared))
        {
            work.Token.ThrowIfCancellationRequested();
            var actual = Disk.Child(client, entry.Path);
            if (schema < 2)
            {
                CheckLegacyLink(actual, entry.Path);
                continue;
            }
            var source = readBaseFile(clientBase.Id, entry);
            Disk.NoLinks(actual);
            if (clientBase.Linked)
            {
                checkAsset(clientBase, entry, source);
                Require(!Path.Exists(actual) || (ownsAssets && SharedAssets.SameFile(source, actual)),
                    "外部资源位置发现同名文件：" + entry.Path);
            }
            else
            {
                Require(CI.Equals(source, actual) || !Path.Exists(actual), "共享路径出现独立文件，已保留原件：" + entry.Path);
                checkAsset(clientBase, entry, source);
            }
        }
    }

    private static void CheckLegacyLink(string path, string relative)
    {
        Disk.NoLinks(path);
        Require(File.Exists(path), "缺少共享资源：" + relative);
        using var stream = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(SharedAssets.GetFileInformationByHandle(stream, out var file), "无法确认资源共享状态：" + relative);
        if (file.Links > 1)
            Require(SharedAssets.Protected(path), "共享文件的写保护已变化，请先校验基底：" + relative);
    }
}
