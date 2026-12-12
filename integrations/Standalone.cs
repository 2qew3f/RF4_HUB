namespace Rf4Hub;

// The standalone distribution supplies package.conf. Pin the manifest itself
// before trusting any path or file hash from the selected local installation.
internal static class Standalone
{
    public const string Channel = "standalone-win64";
    public const string Proof = "package";
    public static IEnumerable<ClientReference> References() =>
        Directory.EnumerateFiles(Combine(Vault.Catalog, "clients", Channel), "*.json")
        .Select(f => Disk.Read<ClientReference>(f));
    private sealed record Package(string Version, string Product, List<Part> Content);
    private sealed record Part(string Path, long Size, string Sha1);

    public static List<SteamDepot.Entry> Read(string root, ClientReference reference)
    {
        var key = reference.Files.Single(x => x.Path == "package.conf");
        var file = Disk.Child(root, key.Path);
        Disk.NoLinks(file);
        Require(reference.Platform == Channel && new FileInfo(file).Length == key.Bytes && key.Bytes is > 0 and < 1048576,
            "独立版清单缺失或大小不符。");
        var bytes = File.ReadAllBytes(file);
        Require(Convert.ToHexStringLower(SHA256.HashData(bytes)) == key.Sha256, "独立版清单与已登记的构建不一致。");
        var json = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
        var package = JsonSerializer.Deserialize<Package>(json, Disk.Json);
        Require(package != null && package.Product == "rf4" && package.Version == reference.GameVersion &&
            package.Content.Count == reference.FileCount && package.Content.Sum(f => f.Size) == reference.PayloadBytes,
            "独立版版本或文件列表异常。");
        var seen = new HashSet<string>(CI) { key.Path };
        var files = new List<SteamDepot.Entry> { new(key.Path, key.Bytes, "") };
        foreach (var part in package.Content)
        {
            var rel = part.Path.Replace('\\', '/');
            Disk.Child(root, rel);
            Require(part.Size >= 0 && part.Sha1.Length == 40 && part.Sha1.All(Uri.IsHexDigit) &&
                !SteamFile(rel) && seen.Add(rel), "独立版清单存在重复路径、其他渠道组件或异常摘要。");
            files.Add(new(rel, part.Size, part.Sha1.ToLowerInvariant()));
        }
        Require(reference.Files.All(x => seen.Contains(x.Path)), "独立版关键文件声明不全。");
        return files;
    }

    public static bool SteamFile(string rel) => GetFileName(rel).ToLowerInvariant() is
        "steam_api64.dll" or "steam_api.dll" or "steam_appid.txt" or "steamclient.dll" or "steamclient64.dll";

    public static void RequireLaunch(ClientBase b, string client)
    {
        Require(b.Channel == Channel && b.Proof == Proof,
            "当前环境使用 Steam 基底。请在 Hub 创建独立版副本，原存档会保留。");
        var reference = References().SingleOrDefault(x => x.BuildId == b.Build && x.GameVersion == b.Version);
        Require(reference != null && b.Count == reference.FileCount + 1, "独立版构建尚未登记，请重新检查基底。");
        Require(!Directory.EnumerateFiles(client).Any(SteamFile), "独立版客户端含有 Steam 组件，已停止启动。请先修复环境。");
        Read(client, reference);
    }
}
