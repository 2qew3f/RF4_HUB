using System.Text.Json;

namespace Rf4Hub;

public sealed partial class Vault
{
    internal static readonly string[] CoreFiles = [
        "LICENSE", "config.example.yaml", "version.json", "rf4ss-build.json", "rf4ss-compatibility.json",
        "bin/admin.exe", "bin/gameserver.exe", "bin/gateway.exe", "bin/seed.exe",
        "server_data/compat_parts.json", "server_data/static.sqlite3",
        "internal/portal/web/framework.css", "internal/portal/web/local.css",
        "internal/portal/web/portal.css", "internal/portal/web/reference-ui.css"
    ];

    // The outer release digest is checked before unpacking. Reject future layouts,
    // unexpected executables and deployment identities before starting any helper.
    internal static void VerifyCore(string source, ServerRelease release, Work work)
    {
        const string error = "服务构建信息与已验证的发布记录不一致。";
        var paths = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
            .Select(p => GetRelativePath(source, p).Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
        var compatibilityPath = Combine(source, "rf4ss-compatibility.json");
        var legacy = !File.Exists(compatibilityPath);
        var expectedFiles = legacy ? CoreFiles.Where(x => x != "rf4ss-compatibility.json").ToArray() : CoreFiles;
        Require(paths.SetEquals(expectedFiles.Append("rf4ss-core.json")), error);
        var manifest = Disk.Read<JsonElement>(Combine(source, "rf4ss-core.json"), 16384);
        var files = manifest.GetProperty("files");
        Require(manifest.GetProperty("schema").GetInt32() == 1 &&
            manifest.GetProperty("layout").GetString() == "hub-core-v1" &&
            manifest.GetProperty("platform").GetString() == "windows-amd64" &&
            manifest.GetProperty("requires").EnumerateArray().Select(x => x.GetString())
                .Order().SequenceEqual(["hub-supervisor", "local-identity"]) &&
            files.EnumerateObject().Count() == expectedFiles.Length, error);
        foreach (var name in expectedFiles)
        {
            var file = Disk.Transfer(Disk.Child(source, name), null, name, work, "核对发布摘要");
            Require(file.Bytes > 0 && files.TryGetProperty(name, out var hash) && hash.GetString() == file.Sha256, error);
        }
        var channel = PreviewTag(release.Tag) ? "preview" : "stable";
        var build = Disk.Read<JsonElement>(Combine(source, "rf4ss-build.json"), 16384);
        var versions = Disk.Read<JsonElement>(Combine(source, "version.json"), 65536);
        Require(build.GetProperty("schema").GetInt32() == 1 && build.GetProperty("component").GetString() == "rf4ss" &&
            build.GetProperty("game").GetString() == release.GameVersion && build.GetProperty("channel").GetString() == channel &&
            build.GetProperty("version").GetString() == release.Tag && build.GetProperty("commit").GetString() == release.CoreCommit &&
            versions.GetProperty("schema").GetInt32() == 1 && versions.GetProperty(channel).GetProperty("version").GetString() == release.Tag, error);
        if (!legacy)
        {
            var info = Disk.Read<JsonElement>(compatibilityPath, 16384);
            Require(info.GetProperty("schema").GetInt32() == 1 && info.GetProperty("component").GetString() == "rf4ss" &&
                info.GetProperty("version").GetString() == release.Tag && info.GetProperty("commit").GetString() == release.CoreCommit &&
                info.GetProperty("channel").GetString() == channel && info.GetProperty("gameVersion").GetString() == release.GameVersion &&
                info.GetProperty("hostApi").GetString() == Vault.Rf4ssHostApi &&
                info.GetProperty("capabilities").ValueKind == JsonValueKind.Array &&
                info.GetProperty("capabilities").EnumerateArray().Select(x => x.GetString() ?? "").All(Vault.Rf4ssCapabilities.Contains), error);
        }
    }
}
