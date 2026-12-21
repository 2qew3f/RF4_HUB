namespace Rf4Hub;

internal static class ItemBindings
{
    // OFCM allocates numeric IDs against the live catalog. Inactive reservations belong
    // to the save, not the mod package, and must survive even a full loader removal.
    internal const string BindingFile = "item-bindings.json";
    internal const string ReservedBindings = "hub-ofcm-bindings.json";
    internal static string BindingPath(Setup setup) => setup.HasClient
        ? "client/Mods/OFCM/.ofcm/content/" + BindingFile
        : "hub-state/" + BindingFile;

    internal sealed record Binding(string ContentId, string SystemId, int NumericId);
    private sealed record Allocation(int Schema, int NextCandidate, Binding[] Items);
    private static readonly JsonSerializerOptions BindingJson = new(Disk.Json)
    {
        PropertyNameCaseInsensitive = false,
        NumberHandling = JsonNumberHandling.Strict
    };

    internal static Binding[] ReadBindings(string path)
    {
        Disk.NoLinks(path);
        const string message = "物品编号记录损坏或重复，请从匹配的备份恢复。";
        Require(File.Exists(path) && new FileInfo(path).Length <= (16 << 20), message);
        try
        {
            using var input = File.OpenRead(path);
            var data = JsonSerializer.Deserialize<Allocation>(input, BindingJson);
            var ids = new HashSet<int>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            Require(data is { Schema: 1, NextCandidate: > 0, Items: not null } &&
                data.Items.All(i => i != null && !string.IsNullOrWhiteSpace(i.ContentId) &&
                    !string.IsNullOrWhiteSpace(i.SystemId) && i.NumericId > 0 &&
                    ids.Add(i.NumericId) && names.Add(i.ContentId)), message);
            return data.Items;
        }
        catch (JsonException) { throw new HubError(message); }
    }

    internal static void CheckBindingFolder(string root)
    {
        const string error = "物品编号目录含未登记的文件，请检查 .ofcm/content。";
        Disk.NoLinks(root);
        foreach (var dir in Directory.EnumerateFileSystemEntries(root))
        {
            Disk.NoLinks(dir);
            Require(GetFileName(dir) == "content" && Directory.Exists(dir), error);
            foreach (var file in Directory.EnumerateFileSystemEntries(dir))
            {
                Disk.NoLinks(file);
                Require(File.Exists(file), error);
                if (GetFileName(file) == BindingFile)
                    ReadBindings(file);
                else
                    Require(GetFileName(file) == BindingFile + ".lock" && new FileInfo(file).Length == 0, error);
            }
        }
    }

    internal static string WorldBindings(string root, Setup setup)
    {
        var file = Disk.Child(root, BindingPath(setup));
        Disk.NoLinks(file);
        if (setup.HasClient)
        {
            var folder = Disk.Child(root,"client/Mods/OFCM/.ofcm");
            if (Path.Exists(folder))
            {
                Require(Directory.Exists(folder), "物品编号目录异常。");
                CheckBindingFolder(folder);
            }
        }
        else if (Path.Exists(file)) ReadBindings(file);
        return file;
    }

    internal static void StageBindings(string root, Setup before, string next, Setup after, Work work)
    {
        var source = WorldBindings(root, before);
        if (File.Exists(source))
            Disk.Transfer(source, Disk.Child(next, BindingPath(after)), BindingFile, work, "保留物品编号");
    }

    // In a staged backup the mapping participates in the same file digest as the DB.
    // Unpack only into the location chosen by the host, never a path from a manifest.
    internal static void UnpackBindings(string data, string next, Setup setup)
    {
        var file = Combine(data, ReservedBindings);
        if (!File.Exists(file)) return;
        ReadBindings(file);
        var target = Disk.Child(next, BindingPath(setup));
        Directory.CreateDirectory(GetDirectoryName(target)!);
        File.Move(file, target);
    }
}
