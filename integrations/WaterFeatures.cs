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
}
