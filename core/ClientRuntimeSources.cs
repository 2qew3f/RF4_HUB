using static Rf4Hub.Vault;

namespace Rf4Hub;

internal sealed class ClientRuntimeSources(string root, IReadOnlyList<Package> packages,
    IReadOnlyList<External> externals, IReadOnlyList<ClientBase> bases, Func<string, string> packagePath)
{
    internal const string NeedScene = "从源码构建 OFCM 0.9 需要完整的场景运行库，请选择对应的发布包或完整本地目录。";

    internal static readonly string[] BootstrapFiles = ["winhttp.dll", "doorstop_config.ini", FrameworkImport.ApiAssembly,
        "BepInEx/plugins/OFCM/Rf4.Ofcm.BepInEx.dll", "BepInEx/plugins/OFCM/Rf4.Ofcm.Core.dll"];
    private static readonly string[] RuntimeFiles = ["BepInEx/core/BepInEx.Unity.IL2CPP.dll",
        "BepInEx/interop/UnityEngine.CoreModule.dll", "dotnet/coreclr.dll"];

    internal static bool InteropOnly(string source) => Directory.Exists(source) &&
        !File.Exists(Combine(source, "ofcm-package.json")) && !Directory.Exists(Combine(source, "BepInEx")) &&
        (CI.Equals(GetFileName(source),"interop") ||
         OfcmInventory.CompilerInterop.Any(name => File.Exists(Combine(source, name + ".dll"))));

    internal static string MissingClient(string? source) => string.IsNullOrWhiteSpace(source)
        ? "客户端增强需要匹配的本机运行组件。可在这里指定已有增强客户端或离线包。"
        : "所选客户端组件不完整或版本不匹配，请重新选择。";

    internal string OfflineClient => Combine(root, "components", "client-" + GameVersion + "-" + OfcmVersion + ".zip");

    // Inspect only known local locations. Never load a DLL, extract a ZIP or
    // traverse arbitrary game folders during a preview.
    private IEnumerable<string> ClientCandidates(string? game)
    {
        var water = Combine(root, "components", "client-" + GameVersion + "-" + WaterApi + ".zip");
        yield return water;
        yield return Combine(AppContext.BaseDirectory, "components", GetFileName(water));
        yield return OfflineClient;
        yield return Combine(AppContext.BaseDirectory, "components", GetFileName(OfflineClient));
        foreach (var file in new[] { OfcmRelease.InteropName, "interop-" + GameVersion + ".zip" })
        {
            yield return Combine(root, "components", file);
            yield return Combine(AppContext.BaseDirectory, "components", file);
        }
        foreach (var entry in externals.Where(x => x.Check.Version == GameVersion))
            yield return entry.Check.Directory;
        foreach (var b in bases.Where(x => x.Version == GameVersion && x.Healthy).OrderByDescending(x => x.Id == game))
            yield return b.Source;
    }
    private static bool MatchesClient(string path, bool build)
    {
        var files = (build ? BootstrapFiles.Take(2) : BootstrapFiles).Concat(RuntimeFiles);
        if (Directory.Exists(path))
        {
            foreach (var file in files)
            {
                var full = Combine(path, file);
                if (!File.Exists(full)) return false;
                Disk.NoLinks(full);
            }
            return build || SupportedApi(FrameworkImport.ApiVersion(Combine(path, FrameworkImport.ApiAssembly)));
        }
        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        if (zip.Entries.Count is 0 or > 12000) return false;
        var entries = zip.Entries.Where(e => e.Length > 0).ToDictionary(e => e.FullName.Replace('\\', '/'), CI);
        const string marker = "BepInEx/interop/UnityEngine.CoreModule.dll";
        var roots = entries.Keys.Where(x => x.EndsWith("/" + marker, StringComparison.OrdinalIgnoreCase))
            .Select(x => x[..^marker.Length]).Where(x => x.Count(c => c == '/') == 1);
        var prefix = entries.ContainsKey(marker) ? "" : roots.SingleOrDefault();
        if (prefix == null || !files.All(f => entries.ContainsKey(prefix + f))) return false;
        if (build) return true;
        var api = entries[prefix + FrameworkImport.ApiAssembly];
        if (api.Length > 4 << 20) return false;
        using var stream = api.Open();
        var bytes = new byte[api.Length];
        stream.ReadExactly(bytes);
        return SupportedApi(FrameworkImport.ApiVersion(new MemoryStream(bytes, false)));
    }
    internal string Select(string? selected, string? game = null, bool build = false, bool playerOnly = false,
        Action<OfcmInventory?>? inspect = null, bool water = false, bool complete = false, OfcmFile? published = null)
    {
        bool manual = !string.IsNullOrWhiteSpace(selected);
        IEnumerable<string> candidates = manual ? [selected!] : (build ? packages
            .Where(p => p.Kind == "framework" && p.GameVersion == GameVersion)
            .Select(p => packagePath(p.Id)) : Enumerable.Empty<string>()).Concat(ClientCandidates(game));
        if (build && !manual)
        {
            var leaf = "interop-" + GameVersion;
            candidates = candidates.Concat([Combine(root, "components", leaf), Combine(AppContext.BaseDirectory, "components", leaf)])
                .Concat(ClientCandidates(game).Where(Directory.Exists).Select(dir => Combine(dir, "BepInEx/interop")));
        }
        foreach (var path in candidates.Distinct(CI))
        {
            if (string.IsNullOrEmpty(path) || !IsPathFullyQualified(path) || path.StartsWith(@"\\") || !Path.Exists(path))
                continue;
            try
            {
                var local = Disk.Input(path);
                if (build && (InteropOnly(local) || InteropBundle.IsArchive(local)))
                {
                    if (water && !playerOnly)
                    {
                        if (!manual) continue;
                        throw new HubError(NeedScene);
                    }
                    if (InteropOnly(local))
                        OfcmInventory.CheckReferences(local, bare:true, playerOnly:playerOnly, water:water, complete:complete);
                    else
                    {
                        InteropBundle.Preview(local, GameVersion, complete);
                        if (!manual && published != null && (new FileInfo(local).Length != published.Bytes ||
                            Disk.Sha(local) != published.Sha256)) continue;
                    }
                    return local;
                }
                if (!manual && !MatchesClient(local, build)) continue;
                var inventory = OfcmInventory.Preview(local, GameVersion, build, playerOnly, water, complete);
                if (build && water && !playerOnly && (inventory?.Api != WaterApi || !inventory.Features.Contains("map.primary@1")))
                {
                    if (!manual) continue;
                    throw new HubError(NeedScene);
                }
                inspect?.Invoke(inventory);
                return local;
            }
            catch (Exception e) when (e is IOException or HubError or UnauthorizedAccessException or
                InvalidDataException or ArgumentException or InvalidOperationException or BadImageFormatException)
            {
                if (manual) throw e as HubError ?? new HubError("无法读取客户端运行库，请检查目录权限或 ZIP 是否完整。");
                // An obsolete optional pack must not mask the next valid source.
            }
        }
        return "";
    }

    internal static string InteropDirectory(string source) => InteropOnly(source) ? source :
        Combine(Archives.FindRoot(source, "BepInEx/core"), "BepInEx/interop");

    internal static IEnumerable<string> RuntimeFilesFrom(string local, bool complete) => complete
        ? InteropBundle.Runtime.Select(name => Disk.Child(local, name))
        : Directory.EnumerateFiles(local, "*.dll");

    internal static string LocalInteropDigest(string source, bool complete, Work work)
    {
        if (File.Exists(source)) return Disk.Transfer(source, null, GetFileName(source), work).Sha256;
        var local = InteropDirectory(source);
        Disk.NoLinks(local);
        return Disk.Digest(RuntimeFilesFrom(local, complete)
            .Select(file => Disk.Transfer(file, null, GetFileName(file), work, "校验缓存")));
    }

    // Both entry points review the same immutable release, exact local input
    // and separate network budgets. A missing cache never expands consent.
    internal InstallStep Review(BuildCatalog catalog, BuildRevision revision, string? selected, Work work,
        ReleaseAssets assets, string? game = null)
    {
        var release = revision.Release ?? throw new HubError("找不到发布组件。");
        var label = "客户端 · MOD 增强版 " + revision.Api;
        if (catalog.Built("framework", revision) is {} ready)
            return new(ClientIntent, label, "已就绪", Revision:revision, PackageId:ready.Id, Digest:ready.Digest);
        var manual = !string.IsNullOrWhiteSpace(selected);
        var cached = !manual && release.Interop is {} bundle && assets.Verified(bundle, work);
        var path = cached ? "" : Select(selected, game, build:true, playerOnly:true,
            water:revision.Api == WaterApi, complete:release.Interop != null, published:release.Interop);
        var published = path.Length == 0;
        Require(!published || !manual && release.Interop != null, MissingClient(selected));
        var playerBytes = assets.Verified(release.Client, work) ? 0 : release.Client.Bytes;
        var interopBytes = published && !cached ? release.Interop!.Bytes : 0;
        Require(catalog.Listed(revision) || playerBytes + interopBytes == 0, "此预览版已下架，请选择可用版本。");
        var digest = published ? null : LocalInteropDigest(path, release.Interop != null, work);
        return new(ClientIntent, label, "安装发布包", playerBytes + interopBytes, path, Revision:revision,
            Client:new(playerBytes, interopBytes, published, digest));
    }
}
