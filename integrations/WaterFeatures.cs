using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Rf4Hub;

public sealed partial class Vault
{
    // Read the actual plug-in without loading it. A missing attribute may also
    // mean an older local build that implements the feature without declaring it.
    internal static HashSet<string> WaterFeatures(string file)
    {
        HashSet<string> result = new(StringComparer.Ordinal);
        try
        {
            Disk.NoLinks(file);
            using var pe = new PEReader(File.OpenRead(file));
            if (!pe.HasMetadata) return result;
            var reader = pe.GetMetadataReader();
            if (!reader.IsAssembly) return result;
            foreach (var handle in reader.GetAssemblyDefinition().GetCustomAttributes())
            {
                var attribute = reader.GetCustomAttribute(handle);
                if (attribute.Constructor.Kind != HandleKind.MemberReference) continue;
                var ctor = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
                if (ctor.Parent.Kind != HandleKind.TypeReference) continue;
                var type = reader.GetTypeReference((TypeReferenceHandle)ctor.Parent);
                if (!reader.StringComparer.Equals(type.Namespace, "System.Reflection") ||
                    !reader.StringComparer.Equals(type.Name, "AssemblyMetadataAttribute")) continue;
                var blob = reader.GetBlobReader(attribute.Value);
                if (blob.ReadUInt16() == 1 && blob.ReadSerializedString() == "OFCM.WaterFeature" &&
                    blob.ReadSerializedString() is { } feature && feature is "nativeShelf" or "boatstation" or "waterStopMarkers")
                    result.Add(feature);
            }
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or UnauthorizedAccessException)
        {
            result.Clear();
        }
        return result;
    }

    private void ReviewWaterFeatures(IEnumerable<ModInfo> mods, Package framework, Package server, List<string> notes)
    {
        HashSet<string>? available = null;
        foreach (var mod in mods)
        {
            if (mod.Contract?.Bindings?.WaterFeatures is not { Count: > 0 } wanted) continue;
            available ??= framework.Id.StartsWith('@') ? [] :
                WaterFeatures(Disk.Child(PackagePath(framework.Id), "BepInEx/plugins/OFCM/Rf4.Ofcm.BepInEx.dll"));
            var missing = wanted.Except(available).Order(StringComparer.Ordinal).Select(key => key switch
            {
                "nativeShelf" => "原版货架",
                "boatstation" => "码头售票",
                _ => "站点传送"
            }).ToArray();
            if (missing.Length != 0)
                notes.Add($"{mod.Name} 使用{string.Join("、", missing)}，当前客户端未确认支持。请核对地图作者指定的 OFCM 版本。");
            if (!wanted.Contains("boatstation") && !wanted.Contains("nativeShelf")) continue;
            static string Revision(Package p) => p.Source.StartsWith("local+", StringComparison.Ordinal) ? p.Source[6..] : p.Source;
            var clientRevision = Revision(framework);
            if (!HashId(clientRevision) || clientRevision != Revision(server))
                notes.Add($"{mod.Name} 的商店需要配套服务端，无法确认双端来自同一 OFCM 版本。请核对两端的构建记录。");
        }
    }
}
