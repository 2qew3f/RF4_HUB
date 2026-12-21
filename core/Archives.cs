using System.IO.Compression;

namespace Rf4Hub;

internal static class Archives
{
    internal static long CheckEntries(ZipArchive archive, string dest, long max = 2L << 30, int maxEntries = 12000)
    {
        Require(archive.Entries.Count > 0 && archive.Entries.Count <= maxEntries, "压缩包文件数量不受支持。");
        long total = 0;
        var names = new HashSet<string>(CI);
        foreach (var entry in archive.Entries)
        {
            Require(entry.Length <= max - total, "解压后的文件总量超出上限。");
            total += entry.Length;
            var name = entry.FullName.TrimEnd('/', '\\');
            Require((entry.ExternalAttributes >> 16 & 0xF000) != 0xA000 &&
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) == 0 &&
                names.Add(Disk.Child(dest, name)), "压缩包包含链接或重复文件。");
        }
        return total;
    }
    internal static bool ServerLogin(string path)
    {
        var name = "/" + path.Replace('\\', '/');
        return name.EndsWith("/bin/join.exe", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("/bin/RF4 开源版启动器.exe", StringComparison.OrdinalIgnoreCase);
    }
    public static void Unpack(string path, string dest, Work work, long max = 2L << 30, int maxEntries = 12000,
        bool serverPackage = false)
    {
        using var archive = ZipFile.OpenRead(path);
        var total = CheckEntries(archive, dest, max, maxEntries);
        Directory.CreateDirectory(dest);
        Disk.Space(dest, total);
        var buffer = new byte[131072];
        long n = 0;
        foreach (var entry in archive.Entries)
        {
            if (entry.Name.Length == 0 || entry.FullName.EndsWith('\\'))
                continue;
            // Only after validating every archive path and size. Older login
            // programs and old player scripts are never extracted or invoked.
            if (serverPackage && (ServerLogin(entry.FullName) || entry.FullName.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)))
            {
                n += entry.Length;
                continue;
            }
            var target = Disk.Child(dest, entry.FullName);
            Directory.CreateDirectory(GetDirectoryName(target)!);
            using var input = entry.Open();
            using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            int read;
            long copied = 0;
            while ((read = input.Read(buffer)) > 0)
            {
                Require((copied += read) <= entry.Length, "解压长度超过清单。");
                output.Write(buffer, 0, read);
                work.Report("解压组件", n += read, total, entry.Name);
            }
            Require(copied == entry.Length, "压缩包内容不完整。");
        }
    }
    public static string FindRoot(string source, string marker, string? alternative = null)
    {
        bool Found(string dir) => Path.Exists(Disk.Child(dir, marker)) ||
            (alternative != null && File.Exists(Disk.Child(dir, alternative)));
        if (Found(source))
            return source;
        var choices = Directory.EnumerateDirectories(source).Where(x =>
            !File.GetAttributes(x).HasFlag(FileAttributes.ReparsePoint) && Found(x)).Take(2).ToArray();
        if (choices.Length == 0 && marker == "mod.json")
            throw new HubError("没有找到 mod.json。请选择单个 MOD 的目录或 ZIP。如果下载的是整合包，请先解压外层，再选择其中的 MOD 压缩包。");
        Require(choices.Length == 1, "请选择只包含一个组件的目录或 ZIP。需要找到 " + marker + "。");
        return choices.Single();
    }
}

public sealed partial class Vault
{
    private Package RegisterPackage(Stage stage, StagedPackage staged, Work work)
    {
        if (staged.FindExisting(State.Packages) is {} existing) return existing;
        var pkg = staged.Describe(NewId(), Now());
        var path = StagedPackage.RecordPath(stage.Path);
        Disk.Write(Combine(path, "index.json"), staged.Files);
        work.Token.ThrowIfCancellationRequested();
        Directory.Move(path, Location("packages", pkg.Id));
        State.Packages.Add(pkg);
        Commit("添加组件", pkg.Label + " " + pkg.Version);
        return pkg;
    }

    private PackageFiles PackagesForInspection() =>
        new(id => State.Package(id), id => Index("packages", id), PackagePath);

    private DeploymentPackages PackagesForDeployment() =>
        new(id => State.Package(id), id => Index("packages", id), PackagePath);

    public Package ImportServer(string zip, Work work, ServerRelease? expected = null, string? expectedHash = null)
    {
        zip = Disk.Input(zip);
        Require(File.Exists(zip) && new FileInfo(zip).Length <= 512L << 20, "请选择社区 Windows 服务端 ZIP。");
        using var locked = File.OpenRead(zip);
        ServerRelease? local = null;
        if (expected == null && expectedHash == null)
        {
            var size = locked.Length;
            var sha = Disk.Sha(zip);
            if (!State.Releases.Any(x => x.Bytes == size && CI.Equals(x.Sha256, sha) ||
                    x.Standalone is { } full && full.Bytes == size && CI.Equals(full.Sha256, sha)))
                local = ServerLocalRelease.Read(zip, work, sha);
        }
        if (local != null)
            Require(!State.Releases.Any(x => x.Tag == local.Tag &&
                (x.Bytes != local.Bytes || !CI.Equals(x.Sha256, local.Sha256))), "该版本已有不同的发布包。");
        var import = ServerImport.Inspect(locked, () => local == null ? State.Releases : State.Releases.Concat([local]).ToList(),
            ResourcePin, expected ?? local,
            expectedHash ?? local?.Sha256, work);
        if (import.FindInitialized(State.Packages) is {} existing) return existing;
        using var stage = new Stage(this);
        var staged = import.Prepare(stage.Path, work, new OfflineResources(CompatibilityBin, InitializeIdentity));
        if (local != null) State.Releases.Add(local);
        return RegisterPackage(stage, staged, work);
    }
}
