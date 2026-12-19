using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Rf4Hub;

// Standalone interop archives contain only the allow-listed managed assemblies
// needed by OFCM. They never grant permission to copy game binaries or metadata.
internal static class InteropBundle
{
    internal const string Manifest = "ofcm-interop.json";
    private const string InteropRoot = "BepInEx/interop";
    private static readonly Regex FileName = new(@"\A[A-Za-z0-9_.-]+\.dll\z", RegexOptions.CultureInvariant);

    internal static bool IsArchive(string path)
    {
        if (!File.Exists(path) || !path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            using var zip = ZipFile.OpenRead(path);
            var names = zip.Entries.Select(e => e.FullName.Replace('\\', '/')).ToArray();
            return names.Contains(Manifest, StringComparer.OrdinalIgnoreCase) ||
                names.Count(x => x.EndsWith("/" + Manifest, StringComparison.OrdinalIgnoreCase)) == 1;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static string Extract(string archive, string stage, Work work, string game)
    {
        var extract = Disk.Child(stage, "interop");
        Archives.Unpack(archive, extract, work, max:256L << 20, maxEntries:64);
        var root = Archives.FindRoot(extract, Manifest);
        Validate(root, game, work);
        return Disk.Child(root, InteropRoot);
    }

    internal static void Validate(string root, string game, Work work)
    {
        var path = Disk.Child(root, Manifest);
        Disk.NoLinks(path);
        Require(File.Exists(path), "独立 interop 包缺少兼容清单。");
        using var doc = Contracts.Parse(File.ReadAllBytes(path));
        var json = doc.RootElement;
        Require(json.GetProperty("schema").GetInt32() == 1 &&
            json.GetProperty("component").GetString() == "ofcm-interop" &&
            json.GetProperty("target").GetString() == "Interop" &&
            json.GetProperty("platform").GetString() == "win-x64" &&
            json.GetProperty("gameVersion").GetString() == game &&
            json.GetProperty("unityVersion").GetString() == "2022.3.62f3" &&
            json.GetProperty("bepInExVersion").GetString() == "6.0.0-be.793+dbc82f0",
            "独立 interop 包与当前游戏或 BepInEx 版本不匹配。");
        var required = json.GetProperty("requiredInterop").EnumerateArray().Select(x => x.GetString()!).ToArray();
        Require(required.Length is > 0 and <= 64 && required.All(x => FileName.IsMatch(x)) &&
            required.Distinct(StringComparer.OrdinalIgnoreCase).Count() == required.Length,
            "独立 interop 包的程序集清单无效。");
        var files = json.GetProperty("files");
        Require(files.ValueKind == System.Text.Json.JsonValueKind.Array && files.GetArrayLength() == required.Length + 1,
            "独立 interop 包的文件清单无效。");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in files.EnumerateArray())
        {
            var rel = item.GetProperty("path").GetString()!.Replace('\\', '/');
            Require(seen.Add(rel) && (rel is "LICENSE" || rel.StartsWith(InteropRoot + "/", StringComparison.Ordinal)),
                "独立 interop 包包含未允许的路径。");
            if (rel == "LICENSE") continue;
            var name = rel[(InteropRoot.Length + 1)..];
            Require(required.Any(x => StringComparer.OrdinalIgnoreCase.Equals(x, name)) && FileName.IsMatch(name),
                "独立 interop 包包含未声明的程序集。");
            var file = Disk.Child(root, rel);
            Disk.NoLinks(file);
            Require(File.Exists(file) && new FileInfo(file).Length == item.GetProperty("bytes").GetInt64() &&
                ServerResources.Digest(item.GetProperty("sha256").GetString()) &&
                Disk.Sha(file) == item.GetProperty("sha256").GetString(), Contracts.Error);
        }
        foreach (var name in required)
            Require(seen.Contains(InteropRoot + "/" + name), "独立 interop 包缺少 " + name);
        var allowed = seen.Append(Manifest).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var actual = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(file => Disk.Rel(root, file).Replace('\\', '/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Require(actual.SetEquals(allowed), "独立 interop 包包含清单外的文件。");
        var interop = Disk.Child(root, InteropRoot);
        Require(Directory.Exists(interop), "独立 interop 包缺少 BepInEx/interop。");
        OfcmInventory.CheckReferences(interop, bare:true, playerOnly:false, water:true);
        Require(!Directory.EnumerateFiles(root, "global-metadata.dat", SearchOption.AllDirectories).Any() &&
            !Directory.EnumerateFiles(root, "GameAssembly.dll", SearchOption.AllDirectories).Any() &&
            !Directory.Exists(Disk.Child(root, "rf4_x64_Data")), "独立 interop 包不能包含游戏文件。");
    }
}
