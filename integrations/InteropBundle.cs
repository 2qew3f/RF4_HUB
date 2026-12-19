using System.IO.Compression;

namespace Rf4Hub;

// Only Hub's reviewed runtime inventory can authorize an assembly. A manifest
// inside a player's ZIP describes its contents, it cannot extend this list.
internal static class InteropBundle
{
    internal const string Manifest = "ofcm-interop.json";
    private const string InteropRoot = "BepInEx/interop/";
    private const string License = "def23f6a4c4f05a86a948d532dbb118bf3c3c4cd38b531fd91783ed963961222";
    private const string Invalid = "独立 interop 包不完整或已损坏，请重新下载。";
    internal static readonly string[] Runtime = ReadRuntime();
    private static string[] ReadRuntime()
    {
        using var input = typeof(InteropBundle).Assembly.GetManifestResourceStream("InteropRuntime.json")
            ?? throw new HubError(Invalid);
        return JsonSerializer.Deserialize<string[]>(input) ?? throw new HubError(Invalid);
    }

    internal static bool IsArchive(string path)
    {
        if (!File.Exists(path) || !path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            using var zip = ZipFile.OpenRead(path);
            return zip.Entries.Any(e => CI.Equals(GetFileName(e.FullName.Replace('\\', '/')), Manifest));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private sealed record Entry(string Path, long Bytes, string Sha256, string Component);
    private sealed record Inventory(string Prefix, bool Complete, Entry[] Files);

    // Check the entire archive before extracting anything, including siblings
    // outside a single optional wrapper directory. During planning read only JSON.
    private static Inventory Inspect(string archive, string game, bool complete)
    {
        try
        {
            using var zip = ZipFile.OpenRead(archive);
            Archives.CheckEntries(zip, archive, max:256L << 20, maxEntries:64);
            var manifest = zip.Entries.Single(e => e.Name == Manifest);
            var prefix = manifest.FullName[..^Manifest.Length];
            Require((prefix == "" || prefix.EndsWith('/') && prefix.Count(c => c == '/') == 1 && !prefix.Contains('\\')) &&
                manifest.Length is > 0 and <= 65536, Invalid);
            using var input = manifest.Open();
            var bytes = new byte[manifest.Length];
            input.ReadExactly(bytes);
            Require(input.ReadByte() == -1, Invalid);
            using var doc = Contracts.Parse(bytes);
            var json = doc.RootElement;
            Require(json.GetProperty("schema").GetInt32() == 1 &&
                json.GetProperty("component").GetString() == "ofcm-interop" &&
                json.GetProperty("target").GetString() == "Interop" &&
                json.GetProperty("platform").GetString() == "win-x64" &&
                json.GetProperty("gameVersion").GetString() == game &&
                json.GetProperty("unityVersion").GetString() == "2022.3.62f3" &&
                json.GetProperty("bepInExVersion").GetString() == "6.0.0-be.793+dbc82f0",
                "独立 interop 包与当前游戏或 BepInEx 版本不匹配。");
            var required = json.GetProperty("requiredInterop").EnumerateArray().Select(x => x.GetString()).ToArray();
            bool Matches(string[] names) => names.Length == required.Length &&
                names.ToHashSet(StringComparer.Ordinal).SetEquals(required!);
            var full = Matches(Runtime);
            Require(full || !complete && Matches(OfcmInventory.WaterInterop.Select(x => x + ".dll").ToArray()), Invalid);
            var files = json.GetProperty("files").Deserialize<Entry[]>(Disk.Json);
            Require(files != null && files.Length == required.Length + 1, Invalid);
            var remaining = required.Select(name => InteropRoot + name).Append("LICENSE").ToHashSet(StringComparer.Ordinal);
            var entries = zip.Entries.ToDictionary(e => e.FullName, StringComparer.Ordinal);
            Require(entries.Count == files.Length + 1, Invalid);
            foreach (var file in files)
            {
                Require(file is { Component:"interop", Bytes: > 0 and <= 128L << 20 } && remaining.Remove(file.Path) &&
                    entries.TryGetValue(prefix + file.Path, out var entry) && file.Bytes == entry.Length &&
                    ServerResources.Digest(file.Sha256) && (file.Path != "LICENSE" || file.Sha256 == License), Invalid);
            }
            Require(remaining.Count == 0 && entries.Values.All(e =>
                (e.ExternalAttributes >> 16 & 0xF000) is 0 or 0x8000 &&
                (e.ExternalAttributes & (int)FileAttributes.Directory) == 0), Invalid);
            return new(prefix, full, files);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or
            FormatException or InvalidDataException or ArgumentException or EndOfStreamException)
        {
            throw new HubError(Invalid);
        }
    }

    internal static void Preview(string archive, string game, bool complete) => Inspect(archive, game, complete);

    internal static string Extract(string archive, string stage, Work work, string game, bool complete = false)
    {
        using var locked = File.OpenRead(Disk.Input(archive));
        var inventory = Inspect(archive, game, complete);
        var extract = Disk.Child(stage, "interop");
        Archives.Unpack(archive, extract, work, max:256L << 20, maxEntries:64);
        var root = inventory.Prefix == "" ? extract : Disk.Child(extract, inventory.Prefix.TrimEnd('/'));
        foreach (var file in inventory.Files)
        {
            var record = Disk.Transfer(Disk.Child(root, file.Path), null, file.Path, work, "核对发布摘要");
            Require(record.Bytes == file.Bytes && record.Sha256 == file.Sha256, Invalid);
        }
        var interop = Disk.Child(root, InteropRoot.TrimEnd('/'));
        OfcmInventory.CheckReferences(interop, bare:true, water:true, complete:inventory.Complete);
        return interop;
    }
}
