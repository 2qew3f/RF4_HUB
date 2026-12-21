using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Rf4Hub;

public sealed partial class Vault
{
    // The fallback release and embedded samples remain pinned to their original API.
    public const string OfcmVersion = "0.8.0";
    public const string WaterApi = "0.9.0";
    internal static bool SupportedApi(string? value) => value is OfcmVersion or WaterApi;
    internal const string GameVersion = "4.0.25034";
    // The provider contract is additive: older releases can have the same API version.
    private bool SupportsContentProviders(Package framework)
    {
        var directory = PackagePath(framework.Id);
        const string contract = "IRf4ContentProvider";
        const string ns = "Rf4.Ofcm.Api";
        try
        {
            using var api = new PEReader(File.OpenRead(Disk.Child(directory, FrameworkImport.ApiAssembly)));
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

    public Package ImportFramework(string source, Work work) => PrepareFramework(source, work, "local", null);
    private Package PrepareFramework(string source, Work work, string origin, string? buildSource, BuildRevision? selected = null)
    {
        source = Disk.Input(source);
        using var stage = new Stage(this);
        var importer = new FrameworkImport(Revision, Combine(Root, "reports/build-client.log"));
        var staged = importer.Prepare(source, stage.Path, work, origin, buildSource, selected);
        return RegisterPackage(stage, staged, work);
    }

    public Package ImportMod(string path, Work work, CommunityMod? expected = null) =>
        ReadPackage(path, work, expected, null);

    private Package ReadPackage(string path, Work work, CommunityMod? expected, string? previewId)
    {
        path = Disk.Input(path);
        using var stage = new Stage(this);
        var staged = ModImport.Prepare(path, stage.Path, work, expected);
        return previewId != null ? staged.Describe(previewId, "") : RegisterPackage(stage, staged, work);
    }
}
