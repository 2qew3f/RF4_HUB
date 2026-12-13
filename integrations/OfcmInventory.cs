namespace Rf4Hub;

// The package can describe files, but only this local list can select them for import.
internal sealed class OfcmInventory
{
    private static readonly string[] Interop = ["BepInEx/interop", "BepInEx/unity-libs"];
    internal static readonly string[] Directories = ["BepInEx/core", "dotnet", .. Interop];
    internal static readonly string[] Files = ["winhttp.dll", "doorstop_config.ini", ".doorstop_version",
        "BepInEx/plugins/OFCM/Rf4.Ofcm.Api.dll", "BepInEx/plugins/OFCM/Rf4.Ofcm.BepInEx.dll",
        "BepInEx/plugins/OFCM/Rf4.Ofcm.Core.dll"];

    private sealed record Framework(int Schema, string BepInExVersion, string UnityVersion, string Interop);
    private sealed record Entry(string Path, string Sha256, long? Bytes, string? Component);
    private sealed record Manifest(int Schema, string Target, string Platform, string ApiVersion, string GameVersion,
        Framework? Framework, Entry[] Files);

    private readonly Dictionary<string, Entry> expected = new(CI);
    private readonly bool local;

    private static bool Under(string path, string[] dirs) =>
        dirs.Any(dir => path.StartsWith(dir + "/", StringComparison.OrdinalIgnoreCase));

    internal static OfcmInventory? Open(string source, string gameVersion)
    {
        var path = Combine(source, "ofcm-package.json");
        if (!File.Exists(path)) return null;
        Disk.NoLinks(path);
        try
        {
            return new OfcmInventory(source, Disk.Read<Manifest>(path, 4 << 20), gameVersion);
        }
        catch (JsonException)
        {
            throw new HubError("无法解析 ofcm-package.json，请重新选择完整的 OFCM 运行库。");
        }
    }

    private OfcmInventory(string source, Manifest data, string gameVersion)
    {
        Require(data.Schema == 1, "不支持此 OFCM 包清单版本。");
        Require(!CI.Equals(data.Target, "Sdk"), "OFCM SDK 用于开发 MOD。请选择带本地互操作组件的客户端运行库。");
        Require((CI.Equals(data.Target, "Client") || CI.Equals(data.Target, "Staging")) &&
            data.Platform == "win-x64", "需要 Windows x64 的 OFCM 客户端运行库。");
        Require(data.ApiVersion == Vault.OfcmVersion && data.GameVersion == gameVersion,
            $"需要适配 {gameVersion} 的 OFCM {Vault.OfcmVersion} 运行库。");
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
            var role = Under(entry.Path, Interop) ? "interop" :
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
        // Older schema 1 inventories have only paths and hashes.
        var bundled = expected.Keys.Any(p => Under(p, Interop));
        local = !bundled;
        if (data.Framework is { } framework)
        {
            Require(framework.Interop == (bundled ? "bundled" : "local"), "OFCM 互操作组件与清单声明不符。");
            foreach (var dll in new[] { "UnityEngine.CoreModule.dll", "Assembly-CSharp.dll" })
            {
                var path = "BepInEx/interop/" + dll;
                if (local)
                    Require(File.Exists(Combine(source, path)),
                        "该 OFCM 包需要本地互操作组件。请补齐 " + path + " 后选择完整的客户端目录。");
                else
                    Require(expected.ContainsKey(path), "OFCM 框架清单缺少 " + path);
            }
        }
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
