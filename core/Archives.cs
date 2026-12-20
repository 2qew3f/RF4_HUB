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
    private Package Collect(string source, Stage stage, string kind, string version, string label, string gameVersion,
        string origin, Work work, ModInfo? mod = null, Func<string, bool>? skip = null, string? serverApi = null,
        HostContract? host = null, ServerPair? pair = null)
    {
        string path = Combine(stage.Path, "record");
        var records = Disk.CopyTree(source, Combine(path, "files"), work, "核对并收录组件", skip);
        Require(records.Count > 0, "组件内容为空。");
        return FinishPackage(path, records, kind, version, label, gameVersion, origin, work, mod, serverApi, host:host, pair:pair);
    }
    private Package FinishPackage(string path, List<FileRecord> files, string kind, string version,
        string label, string gameVersion, string origin, Work work, ModInfo? mod = null, string? serverApi = null, string[]? clientFeatures = null,
        HostContract? host = null, ServerPair? pair = null, string? clientArchive = null)
    {
        var digest = Disk.Digest(files);
        if (State.Packages.Find(x => x.Kind == kind && x.Digest == digest &&
            (kind is not ("framework" or "enhanced") || x.Source == origin && x.ClientArchive == clientArchive)) is { } old)
            return old;
        var pkg = new Package(NewId(), kind, version, label, digest, files.Sum(x => x.Bytes), Now(), gameVersion, mod, origin, serverApi, clientFeatures, host, pair, clientArchive);
        Disk.Write(Combine(path, "index.json"), files);
        work.Token.ThrowIfCancellationRequested();
        Directory.Move(path, Location("packages", pkg.Id));
        State.Packages.Add(pkg);
        Commit("添加组件", label + " " + version);
        return pkg;
    }
    internal void DeployPackage(Package pkg, string target, Work work)
    {
        var files = Index("packages", pkg.Id);
        Require(Disk.Digest(files) == pkg.Digest, "组件清单已发生变化：" + pkg.Label);
        long n = 0;
        foreach (var entry in files)
        {
            if (pkg.Kind is "server" or "enhanced" && Archives.ServerLogin(entry.Path))
                continue;
            var record = Disk.Transfer(Disk.Child(PackagePath(pkg.Id), entry.Path), Disk.Child(target, entry.Path),
                entry.Path, work, "部署 " + pkg.Label, n, pkg.Bytes);
            Require(record.Sha256 == entry.Sha256, "资料库组件已变更：" + entry.Path);
            n += record.Bytes;
        }
    }
    public Package ImportServer(string zip, Work work, ServerRelease? expected = null, string? expectedHash = null)
    {
        zip = Disk.Input(zip);
        Require(File.Exists(zip) && new FileInfo(zip).Length <= 512L << 20, "请选择社区 Windows 服务端 ZIP。");
        using var locked = File.OpenRead(zip);
        var sha = Disk.Transfer(zip, null, "服务端完整包", work).Sha256;
        Require(expectedHash == null || expectedHash == sha, "服务版本已变化，请重新检查。");
        if (ResourcePin is {} pin && pin.Bytes == locked.Length && pin.Sha256 == sha &&
            State.Releases.Find(pin.Matches) is {} approved)
        {
            Require(expected == null || expected == approved, "服务版本已变化，请重新检查。");
            return ImportResources(zip, approved, work);
        }
        var rel = State.Releases.Find(x => x.Sha256 == sha && x.Bytes == locked.Length ||
            x.Standalone is {} full && full.Sha256 == sha && full.Bytes == locked.Length);
        Require(rel != null, "完整包与已收录版本不匹配。请先检查社区发布版本，再重新选择原始 ZIP。");
        Require(expected == null || expected == rel, "服务版本已变化，请重新检查。");
        if (rel.CoreCommit != null && rel.Sha256 == sha)
            return ImportResources(zip, rel, work, core:true);
        using var stage = new Stage(this);
        var extract = Combine(stage.Path, "extract");
        Archives.Unpack(zip, extract, work, serverPackage: true);
        var source = Archives.FindRoot(extract, "bin/launcher.exe");
        foreach (var name in new[]{"bin/seed.exe","bin/launcher.exe","bin/join.json","bin/admin.exe","bin/gateway.exe","bin/gameserver.exe",
            "server_data/static.sqlite3","config.yaml"})
            Require(File.Exists(Disk.Child(source, name)), "服务端缺少 " + name);
        var identity = Combine(source,"rf4ss-build.json");
        HostContract? host = null;
        var sidecar = Combine(source, "rf4ss-compatibility.json");
        Require((rel.CoreCommit == null && rel.Host == null && !File.Exists(sidecar)) || File.Exists(identity), "服务构建信息与已验证的发布记录不一致。");
        if (File.Exists(identity))
        {
            var info = Disk.Read<JsonElement>(identity, 16384);
            Require(info.GetProperty("schema").GetInt32() == 1 && info.GetProperty("component").GetString() == "rf4ss" &&
                info.GetProperty("game").GetString() == rel.GameVersion && info.GetProperty("version").GetString() == rel.Tag &&
                info.GetProperty("channel").GetString() == (rel.Tag.StartsWith("preview-",StringComparison.Ordinal) ? "preview" : "stable") &&
                info.GetProperty("commit").GetString() is {Length: >=7 and <=40} commit && commit.All(char.IsAsciiHexDigit) &&
                (rel.CoreCommit == null || commit == rel.CoreCommit),
                "服务构建信息与已验证的发布记录不一致。");
            host = VerifyHost(info, rel, source, work);
            if (File.Exists(sidecar))
            {
                var other = Contracts.ReleaseHost(Disk.Read<JsonElement>(sidecar, 65536), rel);
                Require(host == other, Contracts.Error);
            }
            else Require(rel.Manifest == null && host == null, Contracts.Error);
        }
        return Collect(source, stage, "server", rel.Tag, "社区原版", rel.GameVersion, "OpenFisherCommunity", work,
            skip: f => CI.Equals(GetFileName(f), "data") || CI.Equals(GetFileName(f), "logs"), host:host);
    }
}
