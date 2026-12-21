using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace Rf4Hub;

public static class Disk
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        MaxDepth = 48,
        AllowDuplicateProperties = false
    };
    public static T Read<T>(string path, long max = 16 << 20)
    {
        Require(new FileInfo(path).Length <= max, "清单过大，已停止读取。");
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<T>(stream, Json) ?? throw new HubError("无法读取空清单。");
    }
    public static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(GetDirectoryName(path)!);
        var tmp = path + "." + NewId() + ".tmp";
        try
        {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, value, Json);
                stream.Flush(true);
            }
            File.Move(tmp, path, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    public static string Canonical(string path) => TrimEndingDirectorySeparator(GetFullPath(path));
    public static bool Inside(string root, string path) =>
        Canonical(path).StartsWith(Canonical(root) + DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    public static string Child(string root, string rel)
    {
        Require(!string.IsNullOrWhiteSpace(rel) && rel.Length < 480, "文件路径为空或太长。");
        var parts = rel.Replace('\\', '/').Split('/');
        foreach (string part in parts)
        {
            Require(part.Length > 0 && !part.EndsWith('.') && !part.EndsWith(' ') &&
                part.IndexOfAny(GetInvalidFileNameChars()) < 0 && !part.Contains(':') &&
                !Regex.IsMatch(part, @"^(con|prn|aux|nul|com[0-9]|lpt[0-9])($|\.)", RegexOptions.IgnoreCase),
                "文件包包含不受支持的路径。");
        }
        var target = GetFullPath(Combine(root, Combine(parts)));
        Require(Inside(root, target), "路径超出了目标目录。");
        return target;
    }
    public static void NoLinks(string path)
    {
        var current = GetFullPath(path);
        while (current != null)
        {
            if (Directory.Exists(current) || File.Exists(current))
                Require((File.GetAttributes(current) & FileAttributes.ReparsePoint) == 0, "不能使用符号链接或目录联接：" + GetFileName(current));
            current = GetDirectoryName(current);
        }
    }
    public static string Input(string path)
    {
        Require(IsPathFullyQualified(path) && !path.StartsWith(@"\\") && (Directory.Exists(path) || File.Exists(path)), "请选择本地现有文件或目录。");
        NoLinks(path);
        return Canonical(path);
    }
    public static IEnumerable<string> Files(string root, Func<string, bool>? skip = null, int depth = 0)
    {
        Require(depth < 44, "目录层级过深。");
        NoLinks(root);
        foreach (var path in Directory.EnumerateFileSystemEntries(root))
        {
            if (skip?.Invoke(path) == true)
                continue;
            var attr = File.GetAttributes(path);
            Require(!attr.HasFlag(FileAttributes.ReparsePoint), "发现链接，已停止读取：" + GetFileName(path));
            if (attr.HasFlag(FileAttributes.Directory))
            {
                foreach (var f in Files(path, skip, depth + 1))
                    yield return f;
            }
            else
                yield return path;
        }
    }
    public static void Remove(string root, string path)
    {
        Require(Inside(root, path), "只允许清理 Hub 数据目录内的项目。");
        NoLinks(path);
        if (!Directory.Exists(path))
            return;
        // Reject directory junctions before recursively removing managed objects.
        _ = Files(path).Count();
        Directory.Delete(path, true);
    }
    public static string Rel(string root, string path) => GetRelativePath(root, path).Replace('\\', '/');
    public static string Sha(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
    public static string Digest(IEnumerable<FileRecord> entries)
    {
        var data = string.Join("\n", entries.OrderBy(f => f.Path, StringComparer.Ordinal).Select(f => f.Sha256 + "  " + f.Path));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(data)));
    }
    internal static void VerifyFiles(string root, IReadOnlyList<FileRecord> entries, Work work, string stage, Func<FileRecord, string>? resolve = null)
    {
        long total = entries.Sum(x => x.Bytes), n = 0;
        foreach (var entry in entries)
        {
            var file = resolve?.Invoke(entry) ?? Child(root, entry.Path);
            Require(File.Exists(file) && new FileInfo(file).Length == entry.Bytes &&
                Transfer(file, null, entry.Path, work, stage, n, total).Sha256 == entry.Sha256,
                "文件缺失或内容发生变化：" + entry.Path);
            n += entry.Bytes;
        }
    }
    public static FileRecord Transfer(string source, string? target, string rel, Work work,
        string stage = "校验文件", long offset = 0, long total = 0, string? depotSha = null)
    {
        NoLinks(source);
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 17, FileOptions.SequentialScan);
        if (target != null)
            Directory.CreateDirectory(GetDirectoryName(target)!);
        using var output = target == null ? null : new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 17);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var steam = depotSha == null ? null : IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        var block = System.Buffers.ArrayPool<byte>.Shared.Rent(1 << 20);
        try
        {
            int read;
            while ((read = input.Read(block)) > 0)
            {
                hash.AppendData(block, 0, read);
                steam?.AppendData(block, 0, read);
                output?.Write(block, 0, read);
                work.Report(stage, offset + input.Position, total == 0 ? input.Length : total, rel);
            }
            if (steam != null)
                Require(Convert.ToHexStringLower(steam.GetHashAndReset()) == depotSha,
                "文件与对应渠道的构建清单不符：" + rel + "。请从原分发渠道恢复后再试。");
            return new(rel, input.Length, Convert.ToHexStringLower(hash.GetHashAndReset()));
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(block); }
    }
    public static List<FileRecord> CopyTree(string source, string target, Work work, string stage, Func<string, bool>? skip = null)
    {
        Require(!Inside(source, target) && !CI.Equals(Canonical(source), Canonical(target)), "不能向源目录内部复制。");
        Directory.CreateDirectory(target);
        var files = Files(source, skip).Take(25001).ToArray();
        Require(files.Length <= 25000, "文件数量超过上限。");
        long total = files.Sum(x => new FileInfo(x).Length), n = 0;
        Space(target, total);
        var list = new List<FileRecord>();
        foreach (var f in files)
        {
            var rel = Rel(source, f);
            var record = Transfer(f, Child(target, rel), rel, work, stage, n, total);
            list.Add(record);
            n += record.Bytes;
        }
        return list;
    }
    public const long ReserveBytes = 128L << 20;
    public static void Space(string path, long bytes)
    {
        var drive = new DriveInfo(GetPathRoot(GetFullPath(path))!);
        var available = drive.AvailableFreeSpace;
        var missing = (decimal)bytes + ReserveBytes - available + 1;
        Require(missing <= 0, $"存储空间不足，还需释放 {Math.Ceiling(missing / (1 << 20)):N0} MiB（已计入 128 MiB 预留空间）。");
    }
}
