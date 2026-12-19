using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Rf4Hub;

// The package can describe files, but only this local list can select them for import.
internal sealed class OfcmInventory
{
    private static readonly string[] Interop = ["BepInEx/interop", "BepInEx/unity-libs"];
    internal static readonly string[] Directories = ["BepInEx/core", "dotnet", .. Interop];
    internal static readonly string[] Files = ["winhttp.dll", "doorstop_config.ini", ".doorstop_version",
        "BepInEx/plugins/OFCM/Rf4.Ofcm.Api.dll", "BepInEx/plugins/OFCM/Rf4.Ofcm.BepInEx.dll",
        "BepInEx/plugins/OFCM/Rf4.Ofcm.Core.dll"];

    internal const string Scene = "tools/ofcm/scene";
    internal static bool SceneFile(string path) => path.StartsWith(Scene + "/", StringComparison.OrdinalIgnoreCase);
    internal string Api { get; }
    internal string[] Features { get; }
    internal IEnumerable<string> SceneFiles => expected.Keys.Where(SceneFile);

    private const string InventoryName = "ofcm-package.json";
    internal static readonly string[] Essential = ["BepInEx/core/BepInEx.Unity.IL2CPP.dll",
        "BepInEx/interop/UnityEngine.CoreModule.dll", "dotnet/coreclr.dll"];
    private sealed record Framework(int Schema, string BepInExVersion, string UnityVersion, string Interop,
        string[]? RequiredInterop, string[]? Features);
    private sealed record Entry(string Path, string Sha256, long? Bytes, string? Component);
    internal sealed record Compatibility(int Schema, string OfcmCommit, string SimulatorCommit, string Stock,
        string? OfcmApi = null, string? Rf4ssHostApi = null, string[]? Capabilities = null)
    {
        internal void Validate(BuildRevision? selected, string? gameVersion = null, string? api = null)
        {
            Require(Schema == 1 && Vault.HashId(OfcmCommit) && Vault.HashId(SimulatorCommit) &&
                Stock != null && System.Text.RegularExpressions.Regex.IsMatch(Stock, @"\Av[0-9]+\.[0-9]+\.[0-9]+\z"),
                "OFCM 兼容清单不完整。");
            if (Rf4ssHostApi == null && OfcmApi == null && Capabilities == null)
            {
                Require(selected == null || (selected.Compatibility == null && selected.Commit == OfcmCommit &&
                    selected.Simulator == SimulatorCommit && selected.Stock == Stock),
                    "OFCM 和服务端来源与本次选择不一致，已保留原搭配。");
                return;
            }
            Require(gameVersion != null && api != null && OfcmApi == api && Rf4ssHostApi != null && Capabilities != null,
                "OFCM 兼容清单不完整。");
            var range = new CompatibilityRange(Rf4ssHostApi, gameVersion, Capabilities);
            Require(range.Valid && (selected == null || (selected.Commit == OfcmCommit && selected.Api == api &&
                selected.Game == gameVersion && range == selected.Compatibility && range.Matches(selected.Host))),
                "OFCM 与 RF4SS Host API 不兼容。");
        }
    }
    internal Compatibility? Lock { get; }
    private sealed record Manifest(int Schema, string Target, string Platform, string ApiVersion, string GameVersion,
        Framework? Framework, Entry[] Files, Compatibility? Compatibility = null);

    private readonly Dictionary<string, Entry> expected = new(CI);
    private readonly bool local;

    private static bool Under(string path, string[] dirs) =>
        dirs.Any(dir => path.StartsWith(dir + "/", StringComparison.OrdinalIgnoreCase));

    internal static OfcmInventory? Open(string source, string gameVersion)
    {
        var path = Combine(source, InventoryName);
        if (!File.Exists(path)) return null;
        Disk.NoLinks(path);
        using var input = File.OpenRead(path);
        return Read(source, input, input.Length, gameVersion, p => File.Exists(Disk.Child(source, p)));
    }

    private static OfcmInventory Read(string source, Stream stream, long length, string gameVersion, Func<string, bool> exists)
    {
        Require(length is > 0 and <= 4 * 1024 * 1024, "OFCM 清单大小异常。");
        var bytes = new byte[(int)length];
        stream.ReadExactly(bytes);
        Require(stream.ReadByte() == -1, "OFCM 清单长度不符。");
        try
        {
            using var input = new MemoryStream(bytes, writable: false);
            var data = JsonSerializer.Deserialize<Manifest>(input, Disk.Json) ?? throw new JsonException();
            return new OfcmInventory(source, data, gameVersion, exists);
        }
        catch (JsonException)
        {
            throw new HubError("无法解析 ofcm-package.json，请重新选择完整的 OFCM 运行库。");
        }
    }

    private OfcmInventory(string source, Manifest data, string gameVersion, Func<string, bool> exists)
    {
        Require(data.Schema == 1, "不支持此 OFCM 包清单版本。");
        Require(!CI.Equals(data.Target, "Sdk"), "OFCM SDK 用于开发 MOD。请选择带本地互操作组件的客户端运行库。");
        Require((CI.Equals(data.Target, "Client") || CI.Equals(data.Target, "Staging")) &&
            data.Platform == "win-x64", "需要 Windows x64 的 OFCM 客户端运行库。");
        Lock = data.Compatibility;
        Lock?.Validate(null, data.GameVersion, data.ApiVersion);
        Api = data.ApiVersion;
        Require(Vault.SupportedApi(Api) && data.GameVersion == gameVersion,
            $"需要匹配的游戏和框架版本（RF4 {gameVersion} / OFCM {Vault.OfcmVersion}, {Vault.WaterApi}）");
        Features = Api == Vault.WaterApi ? data.Framework?.Features ?? [] : [];
        if (Api == Vault.WaterApi)
            Require(Features.Length is > 0 and <= 128 && Features.All(ModContract.ValidFeature) &&
                Features.Distinct(StringComparer.Ordinal).Count() == Features.Length, "OFCM 运行能力清单无效。");
        bool scene = Features.Contains("map.primary@1");
        if (data.Framework is { } fw)
        {
            Require(fw.Schema == 1 && fw.Interop is "local" or "bundled" &&
                (fw.Interop == "local" || CI.Equals(data.Target, "Staging")), "无效的 OFCM 框架清单。");
            Require(fw.UnityVersion == "2022.3.62f3" && fw.BepInExVersion == "6.0.0-be.793+dbc82f0",
                "此 OFCM 包使用的 Unity 或 BepInEx 版本与当前环境不兼容。");
        }
        Require(data.Files is { Length: > 0 }, "OFCM 包缺少文件清单。");
        var seen = new HashSet<string>(CI);
        foreach (var entry in data.Files)
        {
            Require(entry != null && !string.IsNullOrEmpty(entry.Path) && !entry.Path.Contains('\\') &&
                seen.Add(entry.Path), "OFCM 文件路径无效或重复。");
            Disk.Child(source, entry.Path);
            // Import only the isolated scene runtime, never every player tool.
            var role = scene && SceneFile(entry.Path) ? "playerTools" : Under(entry.Path, Interop) ? "interop" :
                Under(entry.Path, Directories) || Files.Contains(entry.Path, CI) ? "framework" : null;
            if (data.Framework != null)
                Require(entry.Bytes >= 0 && !string.IsNullOrEmpty(entry.Component) &&
                    (role != null ? entry.Component == role : entry.Component is not ("framework" or "interop")),
                    "OFCM 文件分类或大小无效：" + entry.Path);
            else
                Require(entry.Component == null, "OFCM 包缺少框架声明。");
            if (role == null) continue;
            Require(entry.Sha256 is { Length: 64 } && entry.Sha256.All(char.IsAsciiHexDigit),
                "OFCM 文件摘要无效：" + entry.Path);
            expected.Add(entry.Path, entry);
        }
        if (scene)
            foreach (var name in new[] { "python.exe", "python311.dll", "python311.zip", "python311._pth",
                "requirements-win-x64.txt", "ofcm_water_scene.py", "packages/UnityPy/__init__.py" })
                Require(expected.ContainsKey(Scene + "/" + name), "OFCM 框架清单缺少 " + Scene + "/" + name);
        // Older schema 1 inventories have only paths and hashes.
        var bundled = expected.Keys.Any(p => Under(p, Interop));
        local = !bundled;
        if (data.Framework is { } framework)
        {
            Require(framework.Interop == (bundled ? "bundled" : "local"), "OFCM 互操作组件与清单声明不符。");
            var required = new HashSet<string>(CI) { "UnityEngine.CoreModule.dll", "Assembly-CSharp.dll" };
            if (Api == Vault.WaterApi)
                required.UnionWith(WaterInterop.Select(name => name + ".dll"));
            if (framework.RequiredInterop is { } declared)
            {
                Require(declared.Length is > 0 and <= 256, "OFCM 互操作组件列表无效。");
                foreach (var name in declared)
                {
                    Require(!string.IsNullOrWhiteSpace(name) && name.Length > 4 && name == GetFileName(name) &&
                        name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase), "OFCM 互操作组件文件名无效。");
                    Disk.Child(source, name);
                    required.Add(name);
                }
            }
            var missing = required.Select(dll => "BepInEx/interop/" + dll)
                .Where(path => local ? !exists(path) : !expected.ContainsKey(path)).Order(CI).ToArray();
            if (missing.Length > 0)
            {
                var paths = string.Join(", ", missing);
                throw new HubError(local
                    ? "该 OFCM 包需要本地互操作组件。请补齐 " + paths + " 后选择完整的客户端目录。"
                    : "OFCM 框架清单缺少 " + paths);
            }
        }
    }

    internal static readonly string[] CompilerInterop = ["UnityEngine.CoreModule", "UnityEngine.UIModule",
        "UnityEngine.UI", "UnityEngine.TextRenderingModule", "Il2Cppmscorlib"];
    internal static readonly string[] WaterInterop = [.. CompilerInterop, "Assembly-CSharp", "UnityEngine.AudioModule",
        "UnityEngine.AnimationModule", "UnityEngine.PhysicsModule", "UnityEngine.TerrainModule", "Unity.InputSystem", "Crest", "CrestOldRF4"];
    internal static readonly string[] CompilerCore = ["Il2CppInterop.Runtime", "BepInEx.Core", "BepInEx.Unity.Common",
        "0Harmony", "Il2CppInterop.HarmonySupport", "BepInEx.Unity.IL2CPP"];

    internal static void CheckReferences(string source, bool bare = false, Dictionary<string,ZipArchiveEntry>? entries = null,
        string prefix = "", bool playerOnly = false, bool water = false, bool complete = false)
    {
        List<string> invalid = [];
        void Inspect(string path, string assembly)
        {
            try
            {
                using var input = OpenReference(path);
                using var pe = new PEReader(input, PEStreamOptions.PrefetchMetadata);
                var meta = pe.GetMetadataReader();
                if (meta.IsAssembly && CI.Equals(meta.GetString(meta.GetAssemblyDefinition().Name), assembly))
                {
                    if (complete && (bare || path.StartsWith("BepInEx/interop/", StringComparison.Ordinal)))
                        foreach (var handle in meta.AssemblyReferences)
                        {
                            var reference = meta.GetString(meta.GetAssemblyReference(handle).Name);
                            if (reference is not ("System.Runtime" or "Il2CppInterop.Common" or "Il2CppInterop.Runtime") &&
                                !InteropBundle.Runtime.Contains(reference + ".dll", StringComparer.Ordinal))
                                throw new HubError(Contracts.Error);
                        }
                    return;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or
                BadImageFormatException or InvalidOperationException or ArgumentException or HubError) { }
            invalid.Add(path);
        }
        Stream OpenReference(string path)
        {
            if (entries == null)
            {
                var file = Disk.Child(source, path);
                Disk.NoLinks(file);
                Require(new FileInfo(file) is { Exists:true, Length: > 0 and <= 128L << 20 }, "无效的程序集。");
                return File.OpenRead(file);
            }
            Require(entries.TryGetValue(prefix + path, out var entry) && entry.Length is > 0 and <= 128L << 20,
                "无效的程序集。");
            using var input = entry.Open();
            var bytes = new byte[entry.Length];
            input.ReadExactly(bytes);
            return new MemoryStream(bytes, false);
        }
        string[] needed = complete ? InteropBundle.Runtime.Select(x => x[..^4]).ToArray() :
            water ? WaterInterop : playerOnly ? ["UnityEngine.CoreModule","Il2Cppmscorlib"] : CompilerInterop;
        foreach (var name in needed.Append("Assembly-CSharp").Distinct(CI))
            Inspect((bare ? "" : "BepInEx/interop/") + name + ".dll", name);
        if (!bare && !playerOnly)
            foreach (var name in CompilerCore) Inspect("BepInEx/core/" + name + ".dll", name);
        Require(invalid.Count == 0, "缺失或无效的构建组件：" + string.Join(", ", invalid));
    }

    // Metadata only. No plug-in code runs during preview.
    internal static OfcmInventory? Preview(string source, string gameVersion, bool compile = false, bool playerOnly = false,
        bool water = false, bool complete = false)
    {
        void Check(Func<string, bool> exists, OfcmInventory? inventory)
        {
            foreach (var file in Essential.Concat(compile && inventory==null ? Files.Take(2) : Files).Where(p => p != ".doorstop_version"))
            {
                Require(exists(file), "客户端运行库缺少 " + file);
                if (inventory != null && !(inventory.local && Under(file, Interop)))
                    Require(inventory.expected.ContainsKey(file), "OFCM 清单未列出必需文件：" + file);
            }
            if (inventory != null)
                foreach (var file in inventory.expected.Keys)
                    Require(exists(file), "缺少 OFCM 清单中的文件：" + file);
        }
        if (Directory.Exists(source))
        {
            var root = Archives.FindRoot(source, "BepInEx/core", InventoryName);
            var manifest = Open(root, gameVersion);
            if (compile) CheckReferences(root, playerOnly:playerOnly, water:water, complete:complete);
            Check(p => File.Exists(Disk.Child(root, p)), manifest);
            return manifest;
        }

        using var zip = ZipFile.OpenRead(source);
        Archives.CheckEntries(zip, source);
        var entries = zip.Entries.Where(e => e.Name.Length > 0 && !e.FullName.EndsWith('\\'))
            .ToDictionary(e => e.FullName.Replace('\\', '/'), CI);
        var roots = new HashSet<string>(CI);
        foreach (var name in entries.Keys)
        {
            var slash = name.IndexOf('/');
            if (Marker(name)) roots.Add("");
            else if (slash >= 0 && Marker(name[(slash + 1)..])) roots.Add(name[..(slash + 1)]);
        }
        static bool Marker(string name) => CI.Equals(name, InventoryName) ||
            name.StartsWith("BepInEx/core/", StringComparison.OrdinalIgnoreCase);
        Require(roots.Contains("") || roots.Count == 1, "请选择只包含一个 OFCM 运行库的 ZIP。");
        var prefix = roots.Contains("") ? "" : roots.Single();
        bool Contains(string path) => entries.ContainsKey(prefix + path);
        OfcmInventory? inventory = null;
        if (entries.TryGetValue(prefix + InventoryName, out var entry))
        {
            using var stream = entry.Open();
            inventory = Read(source, stream, entry.Length, gameVersion, Contains);
        }
        if (compile) CheckReferences(source, false, entries, prefix, playerOnly, water, complete);
        Check(Contains, inventory);
        return inventory;
    }

    // The manifest authenticates the exact packaged bytes. Git can check out
    // the same text as CRLF on Windows and LF in a release job.
    internal static bool SameSource(string packaged, string checkout)
    {
        static string Text(string file) => new UTF8Encoding(false, true)
            .GetString(File.ReadAllBytes(file)).Replace("\r\n", "\n");
        try
        {
            return new FileInfo(packaged) is { Exists: true, Length: > 0 and <= 1 << 20 } &&
                new FileInfo(checkout) is { Exists: true, Length: > 0 and <= 1 << 20 } &&
                Text(packaged) == Text(checkout);
        }
        catch (DecoderFallbackException) { return false; }
    }

    internal void Verify(IEnumerable<FileRecord> copied)
    {
        var remaining = new HashSet<string>(expected.Keys, CI);
        foreach (var file in copied)
        {
            if (local && Under(file.Path, Interop)) continue;
            Require(remaining.Remove(file.Path), "发现 OFCM 清单外的运行库文件：" + file.Path);
            var entry = expected[file.Path];
            Require((entry.Bytes == null || entry.Bytes == file.Bytes) && CI.Equals(entry.Sha256, file.Sha256),
                "OFCM 运行库文件与清单不符：" + file.Path);
        }
        Require(remaining.Count == 0, "缺少 OFCM 清单中的文件：" + remaining.FirstOrDefault());
    }
}
