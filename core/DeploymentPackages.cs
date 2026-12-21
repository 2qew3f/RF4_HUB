namespace Rf4Hub;

// Deployment additionally copies verified bytes to a caller-supplied staging tree.
internal sealed class DeploymentPackages(Func<string, Package> resolve, Func<string, IReadOnlyList<FileRecord>> index,
    Func<string, string> packagePath) : PackageFiles(resolve, index, packagePath)
{
    internal IReadOnlyList<FileRecord> Deploy(Package pkg, string target, Work work)
    {
        var files = CheckedIndex(pkg, "组件清单已发生变化：" + pkg.Label);
        long n = 0;
        foreach (var entry in files)
        {
            if (pkg.Kind is "server" or "enhanced" && Archives.ServerLogin(entry.Path))
                continue;
            var record = Disk.Transfer(Original(pkg, entry.Path), Disk.Child(target, entry.Path),
                entry.Path, work, "部署 " + pkg.Label, n, pkg.Bytes);
            Require(record.Sha256 == entry.Sha256, "资料库组件已变更：" + entry.Path);
            n += record.Bytes;
        }
        return files;
    }
}
