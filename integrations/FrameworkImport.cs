using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using static Rf4Hub.Vault;

namespace Rf4Hub;

internal sealed class FrameworkImport(Func<string, BuildRevision> revision, string buildLog)
{
    internal static string ApiVersion(string library)
    {
        // Read the assembly constant without loading or executing any plug-in.
        using var stream = File.OpenRead(library);
        return ApiVersion(stream);
    }
    internal static string ApiVersion(Stream stream)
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
    internal const string ApiAssembly = "BepInEx/plugins/OFCM/Rf4.Ofcm.Api.dll";

    internal StagedPackage Prepare(string source, string stage, Work work, string origin,
        string? buildSource, BuildRevision? selected)
    {
        if (File.Exists(source))
        {
            var extract = Combine(stage, "zip");
            Archives.Unpack(source, extract, work);
            source = extract;
        }
        source = Archives.FindRoot(source, "BepInEx/core", "ofcm-package.json");
        var inventory = OfcmInventory.Open(source, GameVersion);
        Require(selected?.Compatibility == null || inventory?.Lock != null, "OFCM 兼容清单不完整。");
        inventory?.Lock?.Validate(selected, GameVersion, inventory.Api);
        if (origin == "local" && inventory?.Lock is {} declared) origin = "local+" + declared.OfcmCommit;
        var output = StagedPackage.Payload(stage);
        var list = CopyRuntime(source, output, inventory, buildSource != null, work);
        if (inventory != null && buildSource != null)
        {
            bool legacy = revision(origin).Api != WaterApi;
            foreach (var f in list.Where(f => f.Path.StartsWith("BepInEx/plugins/", StringComparison.OrdinalIgnoreCase) ||
                legacy && OfcmInventory.SceneFile(f.Path)).ToArray())
            {
                File.Delete(Disk.Child(output, f.Path));
                list.Remove(f);
            }
        }
        foreach (var essential in OfcmInventory.Essential)
            Require(File.Exists(Disk.Child(output, essential)), "请提供带本地互操作组件的完整 OFCM 目录，缺少 " + essential);
        if (buildSource != null)
        {
            bool water = revision(origin).Api == WaterApi;
            if (water)
                Require(inventory?.Api == WaterApi && inventory.Features.Contains("map.primary@1") &&
                    OfcmInventory.SameSource(Combine(output, OfcmInventory.Scene, "ofcm_water_scene.py"),
                        Combine(buildSource, "client/tools/native/ofcm_water_scene.py")) &&
                    OfcmInventory.SameSource(Combine(output, OfcmInventory.Scene, "requirements-win-x64.txt"),
                        Combine(buildSource, "client/tools/native/requirements-win-x64.txt")),
                    "源码与独立场景工具不匹配，请选择对应的发布包。");
            ClientSourceBuild.Compile(buildSource, output, work, water, buildLog);
            foreach (var rel in ClientRuntimeSources.BootstrapFiles.Where(x => x.StartsWith("BepInEx/")))
            {
                var file = Disk.Child(output, rel);
                list.Add(new(rel, new FileInfo(file).Length, Disk.Sha(file)));
            }
        }
        var actual = VerifyRuntime(output, origin, inventory, buildSource, selected);
        return new(list, "framework", actual, "OFCM 客户端", GameVersion, origin,
            clientFeatures: actual == WaterApi ? inventory?.Features : null,
            clientArchive: selected?.Release?.Server != null ? selected.Release.Client.Sha256 : null);
    }

    private static List<FileRecord> CopyRuntime(string source, string output, OfcmInventory? inventory,
        bool building, Work work)
    {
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
            if (building && inventory == null && rel.StartsWith("BepInEx/")) continue;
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
        return list;
    }

    private string VerifyRuntime(string output, string origin, OfcmInventory? inventory, string? buildSource,
        BuildRevision? selected)
    {
        var actual = ApiVersion(Combine(output, ApiAssembly));
        Require(SupportedApi(actual), "不支持的 OFCM 接口：" + actual);
        if (selected != null) Require(actual == selected.Api, "发布包与选择的 OFCM 版本不符。");
        if (buildSource == null && inventory != null)
            Require(actual == inventory.Api, "OFCM 清单与接口程序集版本不符。");
        if (actual == WaterApi)
            Require(inventory?.Api == actual, "OFCM 0.9 需要包含运行能力清单的完整客户端包。");
        if (buildSource != null)
            Require(actual == revision(origin).Api, "编译结果与选择的 OFCM 版本不符。");
        var entry = System.Reflection.AssemblyName.GetAssemblyName(Combine(output, "BepInEx/plugins/OFCM/Rf4.Ofcm.BepInEx.dll"));
        Require(entry.Name == "Rf4.Ofcm.BepInEx", "不是 OFCM 客户端运行库。");
        Require(File.ReadLines(Combine(output, "doorstop_config.ini")).Any(line => Regex.IsMatch(line,
            @"^\s*target_assembly\s*=\s*BepInEx[\\/]core[\\/]BepInEx\.Unity\.IL2CPP\.dll\s*$", RegexOptions.IgnoreCase)),
            "框架入口与 BepInEx IL2CPP 不一致。");
        return actual;
    }
}
