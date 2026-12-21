using System.Text.RegularExpressions;

namespace Rf4Hub;

internal static class ModImport
{
    // Keep local and catalog installs within the same budgets as the SDK and gateway.
    internal const long ZipBytes = 1L << 30;
    private const long ModExpandedBytes = 2L << 30;
    private const int ModZipEntries = 8192;

    // Previews and installations inspect the same staged bytes, including bundle companions.
    internal static StagedPackage Prepare(string path, string stage, Work work, CommunityMod? expected)
    {
        if (File.Exists(path))
        {
            if (CI.Equals(GetFileName(path), "mod.json"))
                path = GetDirectoryName(path)!;
            else
            {
                Require(new FileInfo(path).Length is > 0 and <= ZipBytes, "MOD ZIP 应非空且不超过 1 GiB。");
                var folder = Combine(stage, "zip");
                Archives.Unpack(path, folder, work, ModExpandedBytes, ModZipEntries);
                path = folder;
            }
        }
        bool bundle = Directory.Exists(Combine(path, "Mods", "OFCM"));
        if (!bundle) path = Archives.FindRoot(path, "mod.json");
        Require(!Disk.Inside(path, stage), "请单独选择 Mod 根目录。");
        var files = StagedPackage.Payload(stage);
        var list = Disk.CopyTree(path, files, work, "暂存本地 Mod", p => CI.Equals(GetFileName(p), ".git"));
        var manifests = list.Where(f => CI.Equals(GetFileName(f.Path), "mod.json")).Take(2).ToArray();
        Require(manifests.Length == 1, "一次只导入一个 Mod。");
        var folderRel = GetDirectoryName(manifests[0].Path) ?? "";
        var mod = ModManifest.Read(bundle ? Disk.Child(files, folderRel) : files, list);
        if (bundle)
        {
            var root = ModBundle.Root(mod);
            Require(mod.Client && !mod.Server && folderRel.Replace('\\', '/') == root,
                "组合包须包含单个客户端 MOD 和与其标识一致的目录。");
            foreach (var f in list)
                Require(f.Path.StartsWith(root + "/", StringComparison.Ordinal) || ModBundle.IsCompanion(f.Path),
                    "组合包含有未支持的路径：" + f.Path);
            mod = mod with { ClientBundle = true };
        }
        Require(expected == null || (mod.Id == expected.Id && mod.Version == expected.Version),
            "发布包的 MOD 标识或版本与社区名录不同，未导入。");
        if (expected != null)
            Require(mod.Client == expected.Sides.Contains("client") &&
                mod.Server == expected.Sides.Any(x => x.StartsWith("server", StringComparison.Ordinal)) &&
                mod.ApiVersion == expected.ApiVersion, "MOD 运行端或接口与名录不符，请重新预览。");
        return new(list, "mod", mod.Version, mod.Name, mod.GameVersion, expected?.Repo ?? "local", mod);
    }
}

internal static class ModManifest
{
    internal static ModInfo Read(string dir, IReadOnlyList<FileRecord> files)
    {
        var data = Disk.Read<JsonElement>(Combine(dir, "mod.json"), 1048576);
        static string Text(JsonElement elem, string key, string fallback = "") =>
            elem.ValueKind == JsonValueKind.Object && elem.TryGetProperty(key, out var child) ? child.GetString() ?? fallback : fallback;
        static bool Flag(JsonElement elem, string key, bool def = false) =>
            elem.ValueKind == JsonValueKind.Object && elem.TryGetProperty(key, out var child) ? child.GetBoolean() : def;
        static string[] ArrayOf(JsonElement elem, string key) =>
            elem.ValueKind == JsonValueKind.Object && elem.TryGetProperty(key, out var child) ?
                child.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : [];
        static bool Valid(string value) => Regex.IsMatch(value, "^[a-z0-9][a-z0-9._-]{2,127}$") && !value.EndsWith('.');
        var id = Text(data, "id");
        Require(Valid(id), "Mod ID 为空或格式无效。");
        Disk.Child(dir, id);
        var name = Text(data, "name", id);
        var version = Text(data, "version");
        Require(!string.IsNullOrWhiteSpace(version) && version.Length <= 60 && name.Length <= 100, "Mod 缺少版本或名称过长。");
        var deps = ArrayOf(data, "dependencies");
        var after = ArrayOf(data, "loadAfter");
        Require(deps.Concat(after).All(Valid), "依赖 ID 格式不正确。");
        bool client = data.TryGetProperty("client", out var c) && c.ValueKind == JsonValueKind.Object && Flag(c, "enabled", true);
        bool server = data.TryGetProperty("server", out var s) && s.ValueKind == JsonValueKind.Object && Flag(s, "enabled", true);
        var provider = client && c.TryGetProperty("contentProvider", out _) ? Text(c, "contentProvider") : null;
        if (provider != null)
        {
            Require(Valid(provider) && provider != id && deps.Contains(provider, StringComparer.Ordinal),
                "内容包必须在 dependencies 中声明独立的前置 MOD。");
            Require(Text(c, "runtime") == "declarative" && ArrayOf(c, "contentFiles").Length > 0 &&
                !c.TryGetProperty("native", out _) && Text(c, "entry") == "" && Text(c, "entryType") == "",
                "使用前置的内容包需要声明内容文件，客户端入口应由前置 MOD 提供。");
        }
        Require(client || server, "清单没有启用的客户端或服务端部分。");
        Require(Text(data, "scope", "player").Trim().ToLowerInvariant() is "" or "player" or "global", "Mod 作用域应为 player 或 global。");
        if (server)
        {
            Require(Flag(s, "enabled"), "服务端清单需要明确声明 enabled: true。");
            Require(Text(s, "protocol").Trim() is "" or "ofcm.mod.v1", "服务端扩展协议与当前 OFCM 不匹配。");
            Require(!string.IsNullOrWhiteSpace(Text(s, "entry")) || ArrayOf(s, "contentFiles").Any(x => !string.IsNullOrWhiteSpace(x)) ||
                !string.IsNullOrWhiteSpace(Text(s, "configWireDirectory")), "服务端 Mod 缺少入口、内容文件或配置资源目录。");
            Require(!s.TryGetProperty("stateSchemaVersion", out var schema) || schema.GetInt32() >= 0, "服务端数据版本不能为负数。");
            var expectedHash = Text(s, "expectedClientContentHash").Trim();
            Require(expectedHash.Length == 0 || Regex.IsMatch(expectedHash, "^[a-fA-F0-9]{64}$"), "服务端声明的客户端内容摘要格式不正确。");
        }
        var paths = new List<string>();
        foreach (var side in new[] { c, s })
        {
            foreach (var key in new[] { "entry", "nativeEntry" })
            {
                string entry = Text(side, key);
                if (entry.Length > 0)
                    paths.Add(entry);
            }
            paths.AddRange(ArrayOf(side, "contentFiles"));
        }
        if (client)
        {
            var required = ArrayOf(c, "requiredFiles");
            Require(required.Length <= 4096 && required.Distinct(CI).Count() == required.Length &&
                required.All(p => !p.Contains('\\') && p.Split('/').All(x => x.Length > 0 && x is not "." and not "..")),
                "MOD 必需文件路径重复或无效。");
            paths.AddRange(required);
        }
        if (data.TryGetProperty("shared", out var share))
        {
            Require(!share.TryGetProperty("contractVersion", out var contractVersion) || contractVersion.GetInt32() >= 0, "共享契约版本不能为负数。");
            string contract = Text(share, "contractFile", "shared/contract.json");
            if (contract.Length > 0)
                paths.Add(contract);
            paths.AddRange(ArrayOf(share, "files"));
        }
        foreach (var entry in paths)
            Require(File.Exists(Disk.Child(dir, entry)), "Mod 缺少清单声明的文件：" + entry);
        var wire = Text(s, "configWireDirectory");
        string? wireHash = null;
        if (wire.Length > 0)
        {
            var root = Disk.Child(dir, wire);
            Require(File.Exists(Combine(root, "index.json")) && Enumerable.Range(1, 9).All(i => File.Exists(Combine(root, $"type_{i}.bin"))),
                "服务端配置资源不完整。");
            wireHash = Disk.Digest(files.Where(x => Disk.Inside(root, Disk.Child(dir, x.Path)))
                .Select(x => x with { Path = Disk.Rel(root, Disk.Child(dir, x.Path)) }));
        }
        var settings = data.TryGetProperty("settings", out var values) ?
            values.Deserialize<Dictionary<string, string>>(Disk.Json) ?? [] : new Dictionary<string, string>();
        var native = c.ValueKind == JsonValueKind.Object && c.EnumerateObject().Any(p =>
            p.Name.Equals("native", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("patch", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("managedScenes", StringComparison.OrdinalIgnoreCase));
        var info = new ModInfo(id, name, version, Text(data, "apiVersion"), Text(data, "gameVersion", "*"), client, server,
            server && Flag(s, "required"), deps, after, ArrayOf(c, "capabilities").Concat(ArrayOf(s, "capabilities")).Distinct().ToArray(),
            paths.ToArray(), wireHash, native, Flag(data, "enabled", true), settings, ContentProvider: provider);
        return info with { Contract = ModBindings.Inspect(dir, data, info) };
    }
}
