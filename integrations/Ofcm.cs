using System.Text.RegularExpressions;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
namespace Rf4Hub;

public sealed partial class Vault
{
    // The fallback release and embedded samples remain pinned to their original API.
    public const string OfcmVersion = "0.8.0";
    public const string WaterApi = "0.9.0";
    // Keep local and catalog installs within the same budgets as the SDK and gateway.
    internal const long ModZipBytes = 1L << 30, ModExpandedBytes = 2L << 30;
    internal const int ModZipEntries = 8192;
    internal static bool SupportedApi(string? value) => value is OfcmVersion or WaterApi;
    private string AllowedApis(Setup s) => State.Package(s.ServerId).ServerApi == WaterApi
        ? OfcmVersion + "," + WaterApi : OfcmVersion;
    internal const string GameVersion = "4.0.25034";
    internal static string ApiVersion(string library)
    {
        // Read the assembly constant without loading or executing any plug-in.
        using var stream = File.OpenRead(library);
        return ApiVersion(stream);
    }
    private static string ApiVersion(Stream stream)
    {
        using var pe = new PEReader(stream);
        Require(pe.HasMetadata, "无法读取 OFCM 接口信息。");
        var meta = pe.GetMetadataReader();
        foreach (var item in meta.TypeDefinitions)
        {
            var type = meta.GetTypeDefinition(item);
            if (meta.GetString(type.Namespace) != "Rf4.Ofcm.Api" || meta.GetString(type.Name) != "OfcmApi")
                continue;
            foreach (var f in type.GetFields())
            {
                var field = meta.GetFieldDefinition(f);
                if (meta.GetString(field.Name) != "CurrentVersion" || field.GetDefaultValue().IsNil)
                    continue;
                var c = meta.GetConstant(field.GetDefaultValue());
                if (c.TypeCode == ConstantTypeCode.String)
                    return Encoding.Unicode.GetString(meta.GetBlobBytes(c.Value));
            }
        }
        throw new HubError("无法确认 OFCM API 版本。");
    }
    private const string ApiAssembly = "BepInEx/plugins/OFCM/Rf4.Ofcm.Api.dll";
    // The provider contract is additive: older releases can have the same API version.
    private bool SupportsContentProviders(Package framework)
    {
        var directory = PackagePath(framework.Id);
        const string contract = "IRf4ContentProvider";
        const string ns = "Rf4.Ofcm.Api";
        try
        {
            using var api = new PEReader(File.OpenRead(Disk.Child(directory, ApiAssembly)));
            using var core = new PEReader(File.OpenRead(Disk.Child(directory, "BepInEx/plugins/OFCM/Rf4.Ofcm.Core.dll")));
            if (!api.HasMetadata || !core.HasMetadata) return false;
            var types = api.GetMetadataReader();
            var host = core.GetMetadataReader();
            return types.TypeDefinitions.Select(types.GetTypeDefinition).Any(t =>
                       types.GetString(t.Namespace) == ns && types.GetString(t.Name) == contract) &&
                   host.TypeReferences.Select(host.GetTypeReference).Any(t =>
                       host.GetString(t.Namespace) == ns && host.GetString(t.Name) == contract);
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static readonly string[] BootstrapFiles = ["winhttp.dll", "doorstop_config.ini", ApiAssembly,
        "BepInEx/plugins/OFCM/Rf4.Ofcm.BepInEx.dll", "BepInEx/plugins/OFCM/Rf4.Ofcm.Core.dll"];
    private static readonly string[] RuntimeFiles = ["BepInEx/core/BepInEx.Unity.IL2CPP.dll",
        "BepInEx/interop/UnityEngine.CoreModule.dll", "dotnet/coreclr.dll"];

    public Package ImportFramework(string source, Work work) => PrepareFramework(source, work, "local", null);
    private Package PrepareFramework(string source, Work work, string origin, string? buildSource, BuildRevision? selected = null)
    {
        source = Disk.Input(source);
        using var stage = new Stage(this);
        if (File.Exists(source))
        {
            var extract = Combine(stage.Path, "zip");
            Archives.Unpack(source, extract, work);
            source = extract;
        }
        source = Archives.FindRoot(source, "BepInEx/core", "ofcm-package.json");
        var inventory=OfcmInventory.Open(source,GameVersion);
        Require(selected?.Compatibility == null || inventory?.Lock != null, "OFCM 兼容清单不完整。");
        inventory?.Lock?.Validate(selected, GameVersion, inventory.Api);
        if (origin == "local" && inventory?.Lock is {} declared) origin = "local+" + declared.OfcmCommit;
        var releaseApi = selected?.Api;
        string folder = Combine(stage.Path, "record"), output = Combine(folder, "files");
        var list = new List<FileRecord>();
        void Add(string path)
        {
            var rel = Disk.Rel(source, path);
            list.Add(Disk.Transfer(path, Disk.Child(output, rel), rel, work, "导入 OFCM 运行库"));
        }
        foreach (var rel in OfcmInventory.Directories)
        {
            var dir = Disk.Child(source, rel);
            if (Directory.Exists(dir))
                foreach (var f in Disk.Files(dir))
                    Add(f);
        }
        foreach (var rel in OfcmInventory.Files)
        {
            if (buildSource != null && inventory == null && rel.StartsWith("BepInEx/")) continue;
            var path = Disk.Child(source, rel);
            if (File.Exists(path))
                Add(path);
            else
                Require(rel == ".doorstop_version", "框架中缺少 " + rel);
        }
        if (inventory != null)
            foreach (var rel in inventory.SceneFiles)
                Add(Disk.Child(source, rel));
        inventory?.Verify(list);
        if (inventory!=null && buildSource!=null)
        {
            bool legacy = Revision(origin).Api != WaterApi;
            foreach (var f in list.Where(f => f.Path.StartsWith("BepInEx/plugins/", StringComparison.OrdinalIgnoreCase) ||
                legacy && OfcmInventory.SceneFile(f.Path)).ToArray())
            {
                File.Delete(Disk.Child(output,f.Path));
                list.Remove(f);
            }
        }
        foreach (var essential in OfcmInventory.Essential)
            Require(File.Exists(Disk.Child(output, essential)), "请提供带本地互操作组件的完整 OFCM 目录，缺少 " + essential);
        if (buildSource != null)
        {
            bool water = Revision(origin).Api == WaterApi;
            if (water)
                Require(inventory?.Api == WaterApi && inventory.Features.Contains("map.primary@1") &&
                    OfcmInventory.SameSource(Combine(output, OfcmInventory.Scene, "ofcm_water_scene.py"),
                        Combine(buildSource, "client/tools/native/ofcm_water_scene.py")) &&
                    OfcmInventory.SameSource(Combine(output, OfcmInventory.Scene, "requirements-win-x64.txt"),
                        Combine(buildSource, "client/tools/native/requirements-win-x64.txt")),
                    "源码与独立场景工具不匹配，请选择对应的发布包。");
            CompileClient(buildSource, output, work, water);
            foreach (var rel in BootstrapFiles.Where(x => x.StartsWith("BepInEx/")))
            {
                var file = Disk.Child(output, rel);
                list.Add(new(rel, new FileInfo(file).Length, Disk.Sha(file)));
            }
        }
        var actual = ApiVersion(Combine(output, ApiAssembly));
        Require(SupportedApi(actual), "不支持的 OFCM 接口：" + actual);
        if (releaseApi != null) Require(actual == releaseApi, "发布包与选择的 OFCM 版本不符。");
        if (buildSource == null && inventory != null)
            Require(actual == inventory.Api, "OFCM 清单与接口程序集版本不符。");
        if (actual == WaterApi)
            Require(inventory?.Api == actual, "OFCM 0.9 需要包含运行能力清单的完整客户端包。");
        if (buildSource != null)
            Require(actual == Revision(origin).Api, "编译结果与选择的 OFCM 版本不符。");
        var entry = System.Reflection.AssemblyName.GetAssemblyName(Combine(output, "BepInEx/plugins/OFCM/Rf4.Ofcm.BepInEx.dll"));
        Require(entry.Name == "Rf4.Ofcm.BepInEx", "不是 OFCM 客户端运行库。");
        Require(File.ReadLines(Combine(output, "doorstop_config.ini")).Any(line => Regex.IsMatch(line,
            @"^\s*target_assembly\s*=\s*BepInEx[\\/]core[\\/]BepInEx\.Unity\.IL2CPP\.dll\s*$", RegexOptions.IgnoreCase)),
            "框架入口与 BepInEx IL2CPP 不一致。");
        return FinishPackage(folder, list, "framework", actual, "OFCM 客户端", GameVersion, origin, work,
            clientFeatures: actual == WaterApi ? inventory?.Features : null,
            clientArchive: selected?.Release?.Server != null ? selected.Release.Client.Sha256 : null);
    }

    public Package ImportMod(string path, Work work, CommunityMod? expected = null) =>
        ReadPackage(path, work, expected, null);

    private Package ReadPackage(string path, Work work, CommunityMod? expected, string? previewId)
    {
        path = Disk.Input(path);
        using var stage = new Stage(this);
        if (File.Exists(path))
        {
            if (CI.Equals(GetFileName(path), "mod.json"))
                path = GetDirectoryName(path)!;
            else
            {
                Require(new FileInfo(path).Length is > 0 and <= ModZipBytes, "MOD ZIP 应非空且不超过 1 GiB。");
                var folder = Combine(stage.Path, "zip");
                Archives.Unpack(path, folder, work, ModExpandedBytes, ModZipEntries);
                path = folder;
            }
        }
        bool bundle = Directory.Exists(Combine(path,"Mods","OFCM"));
        if (!bundle) path = Archives.FindRoot(path, "mod.json");
        Require(!Disk.Inside(path, stage.Path), "请单独选择 Mod 根目录。");
        var output = Combine(stage.Path, "record");
        var files = Combine(output, "files");
        var list = Disk.CopyTree(path, files, work, "暂存本地 Mod", p => CI.Equals(GetFileName(p), ".git"));
        Require(list.Count(f => CI.Equals(GetFileName(f.Path), "mod.json")) == 1, "一次只导入一个 Mod。");
        var folderRel = GetDirectoryName(list.Single(f => CI.Equals(GetFileName(f.Path), "mod.json")).Path) ?? "";
        var mod = ReadMod(bundle ? Disk.Child(files, folderRel) : files, list);
        if (bundle)
        {
            Require(mod.Client && !mod.Server && folderRel.Replace('\\','/') == BundleRoot(mod),
                "组合包须包含单个客户端 MOD 和与其标识一致的目录。");
            foreach (var f in list)
                Require(f.Path.StartsWith(BundleRoot(mod)+"/", StringComparison.Ordinal) || IsCompanion(f.Path),
                    "组合包含有未支持的路径：" + f.Path);
            mod = mod with { ClientBundle = true };
        }
        Require(expected == null || (mod.Id == expected.Id && mod.Version == expected.Version),
            "发布包的 MOD 标识或版本与社区名录不同，未导入。");
        if (expected != null)
            Require(mod.Client == expected.Sides.Contains("client") &&
                mod.Server == expected.Sides.Any(x => x.StartsWith("server", StringComparison.Ordinal)) &&
                mod.ApiVersion == expected.ApiVersion, "MOD 运行端或接口与名录不符，请重新预览。");
        if (previewId != null)
            return new(previewId, "mod", mod.Version, mod.Name, Disk.Digest(list), list.Sum(f => f.Bytes),
                "", mod.GameVersion, mod, expected!.Repo);
        return FinishPackage(output, list, "mod", mod.Version, mod.Name, mod.GameVersion, expected?.Repo ?? "local", work, mod);
    }

    internal static ModInfo ReadMod(string dir, List<FileRecord> files)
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
