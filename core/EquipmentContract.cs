using System.Text.Json.Nodes;

namespace Rf4Hub;

public sealed partial class Vault
{
    // A checksum change normally retires a provider. A data-only presentation
    // revision can instead prove the same contract, without running mod code.
    private bool PreservesEquipment(Package previous, Package next)
    {
        const string provider = "community.ofcm.content-foundation";
        if (previous.Mod is not { ContentProvider: provider } old ||
            next.Mod is not { ContentProvider: provider } current || current.Id != old.Id ||
            old.NativePatch || current.NativePatch || next.Id.StartsWith('@')) return false;
        try
        {
            return JsonNode.DeepEquals(EquipmentContract(previous), EquipmentContract(next));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or HubError or
                                 JsonException or InvalidOperationException or ArgumentException or FormatException)
        {
            // Incomplete, unrecognised and malformed packs follow the normal
            // ownership check. They cannot opt in by declaring compatibility.
            return false;
        }
    }

    private JsonObject EquipmentContract(Package package)
    {
        const string invalid = "无法核对内容包的装备定义。";
        var files = Index("packages", package.Id);
        Require(Disk.Digest(files) == package.Digest, invalid);
        var remaining = files.ToDictionary(f => f.Path, StringComparer.Ordinal);
        var dir = PackagePath(package.Id);
        JsonObject Read(string relative)
        {
            var file = Disk.Child(dir, relative);
            Disk.NoLinks(file);
            Require(remaining.Remove(relative, out var record) && Disk.Sha(file) == record.Sha256, invalid);
            return Disk.Read<JsonObject>(file);
        }

        var manifest = Read("mod.json");
        var client = manifest["client"]?.AsObject() ?? throw new HubError(invalid);
        Require((string?)client["runtime"] == "declarative" &&
            (string?)manifest["server"]?["runtime"] == "none" &&
            (string?)client["contentProvider"] == package.Mod!.ContentProvider &&
            (string?)manifest["id"] == package.Mod.Id && client["contentFiles"] is JsonArray &&
            JsonNode.DeepEquals(client["contentFiles"], manifest["server"]?["contentFiles"]), invalid);

        manifest.Remove("version");
        if (client["capabilities"] is JsonArray caps)
            for (int i = caps.Count - 1; i >= 0; i--)
                if ((string?)caps[i] == "content.assets") caps.RemoveAt(i);
        var definitions = new JsonArray();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var visuals = new Dictionary<string, string>(StringComparer.Ordinal);
        var used = new Dictionary<string, string>(StringComparer.Ordinal);
        var referenced = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in client["contentFiles"]!.AsArray())
        {
            var data = Read((string?)path ?? throw new HubError(invalid));
            Require(data.Count == 1 && data["content"] is JsonArray, invalid);
            foreach (var node in data["content"]!.AsArray())
            {
                var row = node?.DeepClone().AsObject() ?? throw new HubError(invalid);
                var id = (string?)row["id"] ?? throw new HubError(invalid);
                Require(id.StartsWith(package.Mod.Id + ".", StringComparison.Ordinal) && ids.Add(id), invalid);
                var props = row["properties"]?.AsObject();
                switch ((string?)row["kind"])
                {
                    case "asset":
                        var bundle = (string?)row["bundleFile"] ?? throw new HubError(invalid);
                        var type = (string?)row["assetKind"] ?? throw new HubError(invalid);
                        Require(row.All(p => p.Key is "kind" or "id" or "assetKind" or "bundleFile" or "assetPath" or "properties") &&
                            type is "ItemModel" or "ItemIcon" && bundle.StartsWith("assets/", StringComparison.Ordinal) &&
                            bundle.EndsWith(".bundle", StringComparison.Ordinal) &&
                            ((string?)row["assetPath"])?.EndsWith(type == "ItemModel" ? ".prefab" : ".asset",
                                StringComparison.OrdinalIgnoreCase) == true &&
                            props?.All(p => p.Key is "sha256" or "unityVersion") == true &&
                            !string.IsNullOrWhiteSpace((string?)props["unityVersion"]), invalid);
                        var hash = (string?)props!["sha256"] ?? throw new HubError(invalid);
                        Require(!visuals.TryGetValue(bundle, out var seen) || seen == hash, invalid);
                        visuals[bundle] = hash;
                        referenced.Add(id, type);
                        continue;
                    case "item":
                        Require((string?)row["systemId"] == id && !string.IsNullOrEmpty((string?)row["templateSystemId"]), invalid);
                        var slots = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var key in new[] { "previewModel", "previewEffect", "shopIcon" })
                            if (props?.Remove(key, out var value) == true)
                            {
                                var slot = (string?)value ?? throw new HubError(invalid);
                                var required = key == "shopIcon" ? "ItemIcon" : "ItemModel";
                                Require(slots.Add(slot) && (!used.TryGetValue(slot, out var known) || known == required), invalid);
                                used[slot] = required;
                            }
                        if (row.Remove("assetIds", out var assets))
                            Require(assets is JsonArray list && slots.Count == list.Count && slots.SetEquals(list.Select(v => (string)v!)), invalid);
                        else Require(slots.Count == 0, invalid);
                        props?.Remove("manufacturer");
                        props?.Remove("description");
                        if (props?.Count == 0) row.Remove("properties");
                        break;
                    case "shop":
                        props?.Remove("manufacturer");
                        if (row["data"]?["items"] is JsonArray offers)
                            foreach (var offer in offers) offer?.AsObject().Remove("description");
                        break;
                }
                definitions.Add(row);
            }
        }
        Require(used.Count == referenced.Count && used.All(x => referenced.GetValueOrDefault(x.Key) == x.Value)
            && remaining.Count == visuals.Count, invalid);
        foreach (var (path, hash) in visuals)
        {
            var file = Disk.Child(dir, path);
            Disk.NoLinks(file);
            Require(remaining.TryGetValue(path, out var entry) && CI.Equals(entry.Sha256, hash) &&
                Disk.Sha(file) == entry.Sha256, invalid);
        }
        return new JsonObject { ["manifest"] = manifest, ["definitions"] = definitions };
    }
}
