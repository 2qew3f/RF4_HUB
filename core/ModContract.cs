using System.Text.RegularExpressions;

namespace Rf4Hub;

// Persist only the small summary. The detailed index belongs to this preview,
// not to library.json (a content pack can have thousands of definitions).
public sealed record ModContract(string[] Client, string[] Server, int Waters, int Fish, int Items)
{
    [JsonIgnore] internal ModBindings? Bindings { get; init; }
    internal static bool ValidFeature(string? id) => id is { Length: > 2 and <= 96 } &&
        Regex.IsMatch(id, @"\A[a-z][a-z0-9._-]*@[1-9][0-9]*\z", RegexOptions.CultureInvariant);
}

internal sealed class ModBindings
{
    internal readonly Dictionary<string, string> Claims = new(StringComparer.Ordinal);
    internal readonly HashSet<string> WaterFeatures = new(StringComparer.Ordinal);
    internal readonly HashSet<string> Exports = new(StringComparer.Ordinal);
    internal readonly List<(string Provider, string Key)> Imports = [];

    private static JsonElement Field(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var v) ? v : default;
    private static string Text(JsonElement obj, string name) =>
        Field(obj, name) is { ValueKind: JsonValueKind.String } value ? value.GetString()!.Trim() : "";

    private static string SystemKey(string owner, string key)
    {
        if (!key.StartsWith('@')) return key;
        Require(Regex.IsMatch(key, @"\A@[a-z0-9_]{1,74}\z"), "无效的包内标识：" + owner + " / " + key);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(owner));
        return "ofcm_" + Convert.ToHexStringLower(hash.AsSpan(0, 8)) + "_" + key[1..];
    }

    internal static ModContract Inspect(string dir, JsonElement manifest, ModInfo mod)
    {
        var rule = Field(manifest, "requiresRuntime");
        Require(rule.ValueKind is JsonValueKind.Undefined or JsonValueKind.Object &&
            (rule.ValueKind != JsonValueKind.Object || rule.EnumerateObject().All(p => p.Name is "client" or "server")),
            "运行要求格式无效：" + mod.Id + " / requiresRuntime");
        SortedSet<string> ReadSide(string side)
        {
            var set = new SortedSet<string>(StringComparer.Ordinal);
            var list = Field(rule, side);
            if (list.ValueKind == JsonValueKind.Undefined) return set;
            Require(list.ValueKind == JsonValueKind.Array && list.GetArrayLength() <= 32,
                "运行要求格式无效：" + mod.Id + " / requiresRuntime." + side);
            foreach (var row in list.EnumerateArray())
            {
                var value = row.ValueKind == JsonValueKind.String ? row.GetString()?.Trim() : null;
                Require(ModContract.ValidFeature(value), "运行能力无效：" + mod.Id + " / requiresRuntime." + side);
                set.Add(value!);
            }
            return set;
        }
        var client = ReadSide("client");
        var server = ReadSide("server");
        void Both(string name) { client.Add(name); server.Add(name); }
        var bindings = new ModBindings();
        var waters = new HashSet<string>();
        var goods = new HashSet<string>();
        var fish = new HashSet<string>();

        void Claim(string kind, string key, string id)
        {
            if (key.Length == 0) return;
            Require(key.Length <= 512, "内容标识过长：" + mod.Id);
            var name = kind + ":" + key;
            Require(!bindings.Claims.TryGetValue(name, out var previous) || previous == id,
                "重复的对象标识：" + mod.Id + " / " + name);
            bindings.Claims[name] = id;
        }

        string Register(JsonElement row)
        {
            var id = Text(row, "id");
            var kind = Text(row, "kind").ToLowerInvariant();
            var props = Field(row, "properties");
            string Value(string key) => Text(row, key) is { Length: > 0 } s ? s : Text(props, key);
            Require(id.Length is > 0 and <= 256 && kind.Length > 0, "缺少有效的内容 ID 或类型：" + mod.Id);
            Claim("content", id, kind);
            if (kind == "item")
            {
                Claim("item", SystemKey(mod.Id, Value("systemId")), id);
                if (Text(props,"exportItem") == "true")
                {
                    goods.Add(id);
                    Both("placement.item@1");
                }
            }
            if (kind == "fish")
            {
                var key = SystemKey(mod.Id, Value("fishKey"));
                Claim("fish", key, id);
                if (Text(props,"exportFish") == "true" && key.Length > 0)
                {
                    bindings.Exports.Add(key);
                    fish.Add(id);
                    if (mod.ApiVersion == Vault.WaterApi) Both("placement.fish@1");
                }
            }
            if (kind != "map") return id;
            var data = Field(row, "data");
            foreach (var key in new[] { id, Value("mapKey"), Value("sceneName"),
                Value("serverLocationKey"), Value("sceneAssetPath") })
                Claim("map", key.Replace('\\', '/').ToLowerInvariant(), id);
            var roster = Field(data, "fishRoster");
            if (roster.ValueKind == JsonValueKind.Array)
                foreach (var species in roster.EnumerateArray())
                    if (Text(species, "providerModId") is { Length: > 0 } owner)
                        bindings.Imports.Add((owner, SystemKey(owner, Text(species, "fishKey"))));
            if (Text(Field(data, "travel"), "mode") != "independent") return id;
            waters.Add(id);
            Both("map.primary@1");
            server.Add("water.habitat@1");
            var water = Field(data, "waterRuntime");
            Require(Value("sceneName") == Value("mapKey") && Value("mapKey").StartsWith("level_") &&
                Value("serverLocationKey").Length > 0 && water.ValueKind == JsonValueKind.Object &&
                Field(Field(data, "travel"), "templateLevelKey").ValueKind == JsonValueKind.Undefined &&
                Value("hostLevel") == "", "请核对独立水域的地点和场景声明：" + mod.Id + " / " + id);
            if (Field(water, "transport").ValueKind == JsonValueKind.Object) Both("vehicle.seat@1");
            if (Field(water, "services").ValueKind == JsonValueKind.Object) Both("water.services@1");
            // Optional extensions shipped across different builds of the same API.
            // They are advisory, unlike an explicit requiresRuntime constraint.
            if (Field(Field(water, "services"), "ticketItemIds").ValueKind == JsonValueKind.Object)
                bindings.WaterFeatures.Add("boatstation");
            if (Text(props, "waterStopMarkers") == "lifebuoy")
                bindings.WaterFeatures.Add("waterStopMarkers");
            if (Field(data, "pointsOfInterest") is { ValueKind: JsonValueKind.Array } points)
                foreach (var point in points.EnumerateArray())
                {
                    if (Text(point, "kind") != "shop") continue;
                    if (Text(Field(point, "properties"), "nativeShelf").Length > 0)
                        bindings.WaterFeatures.Add("nativeShelf");
                    if (Text(point, "interaction") == "boatstation")
                        bindings.WaterFeatures.Add("boatstation");
                }
            return id;
        }

        // Each side loads its own catalog. Shared files are parsed once, but
        // a second declaration on the same side is an ambiguous definition.
        var files = new Dictionary<string, string[]>(CI);
        foreach (var side in new[] { mod.Client ? "client" : "", mod.Server ? "server" : "" })
        {
            var paths = Field(Field(manifest, side), "contentFiles");
            if (side == "" || paths.ValueKind != JsonValueKind.Array) continue;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in paths.EnumerateArray())
            {
                var file = Disk.Child(dir, part.GetString()!);
                if (!files.TryGetValue(file, out var ids))
                {
                    Disk.NoLinks(file);
                    var content = Field(Disk.Read<JsonElement>(file), "content");
                    // Legacy providers can have data files without a declarative catalog.
                    if (mod.ApiVersion == Vault.OfcmVersion && content.ValueKind == JsonValueKind.Undefined) continue;
                    Require(content.ValueKind == JsonValueKind.Array, "缺少 content 数组：" + mod.Id + " / " + part);
                    files[file] = ids = content.EnumerateArray().Select(Register).ToArray();
                }
                foreach (var id in ids)
                    Require(seen.Add(id), "重复的对象标识：" + mod.Id + " / " + side + " / " + id);
            }
        }
        Require(mod.ApiVersion == Vault.WaterApi || server.Count + client.Count == 0,
            "requiresRuntime 需要 OFCM 0.9.0：" + mod.Id);
        Require(server.Count == 0 || mod.Server, "requiresRuntime.server 需要启用服务端部分：" + mod.Id);
        return new([.. client], [.. server], waters.Count, fish.Count, goods.Count) { Bindings = bindings };
    }
}

public sealed partial class Vault
{
    // Planning never executes a selected CLI, plug-in, or sidecar.
    internal static readonly string[] Client09 = ["content.provider@1", "content.registry@1", "map.primary@1",
        "placement.fish@1", "placement.item@1", "vehicle.seat@1", "water.services@1"];
    private static readonly string[] Server09 = ["map.primary@1", "placement.fish@1", "placement.item@1",
        "vehicle.seat@1", "water.habitat@1", "water.services@1"];

    private ModInfo ReadContract(Package package)
    {
        var mod = package.Mod!;
        if (mod.Contract?.Bindings != null || package.Id.StartsWith('@')) return mod;
        var path = PackagePath(package.Id);
        if (mod.ClientBundle) path = Disk.Child(path, BundleRoot(mod));
        var file = Disk.Child(path, "mod.json");
        Disk.NoLinks(file);
        var manifest = Disk.Read<JsonElement>(file, 1 << 20);
        return mod with { Contract = ModBindings.Inspect(path, manifest, mod) };
    }

    private static void CheckContracts(Dictionary<string, ModInfo> selected, Package? framework, Package srv,
        List<string> blocks)
    {
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var mod in selected.Values)
        {
            if (mod.ApiVersion == WaterApi)
            {
                if (mod.Client && framework?.Version != WaterApi)
                    blocks.Add($"需要 OFCM 0.9.0 客户端：{mod.Id}");
                if (mod.Server && srv.ServerApi != WaterApi)
                    blocks.Add($"需要 OFCM 0.9.0 服务端：{mod.Id}");
            }
            if (mod.Contract is not { } contract) continue;
            foreach (var feature in contract.Client)
                if (framework?.Version != WaterApi || !Client09.Contains(feature) ||
                    framework.ClientFeatures?.Contains(feature) != true)
                    blocks.Add($"客户端缺少运行能力：{mod.Id} / {feature}");
            foreach (var feature in contract.Server)
                if (srv.ServerApi != WaterApi || !Server09.Contains(feature))
                    blocks.Add($"服务端缺少运行能力：{mod.Id} / {feature}");
            if (contract.Bindings is not { } index) continue;
            foreach (var key in index.Claims.Keys)
                if (!owners.TryAdd(key, mod.Id))
                    blocks.Add($"内容标识冲突：{mod.Id} / {owners[key]} / {key}");
            foreach (var (provider, key) in index.Imports.Distinct())
                if (mod.Id == provider || !mod.Dependencies.Contains(provider) ||
                    !selected.TryGetValue(provider, out var source) || source.Contract?.Bindings?.Exports.Contains(key) != true)
                    blocks.Add($"缺少直接依赖或鱼种导出：{mod.Id} / {provider} / {key}");
        }
    }
}
