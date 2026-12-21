using System.Text.Json;

namespace Rf4Hub;

internal static class ServerManifest
{
    internal static readonly string[] CoreFiles = [
        "LICENSE", "config.example.yaml", "version.json", "rf4ss-build.json",
        "bin/admin.exe", "bin/gameserver.exe", "bin/gateway.exe", "bin/seed.exe",
        "server_data/compat_parts.json", "server_data/static.sqlite3",
        "internal/portal/web/framework.css", "internal/portal/web/local.css",
        "internal/portal/web/portal.css", "internal/portal/web/reference-ui.css"
    ];

    // The outer release digest is checked before unpacking. Reject future layouts,
    // unexpected executables and deployment identities before starting any helper.
    internal static HostContract? VerifyCore(string source, ServerRelease release, Work work)
    {
        const string error = "服务构建信息与已验证的发布记录不一致。";
        var paths = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
            .Select(p => GetRelativePath(source, p).Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
        Require(paths.SetEquals(CoreFiles.Append("rf4ss-core.json")), error);
        var manifest = Disk.Read<JsonElement>(Combine(source, "rf4ss-core.json"), 16384);
        var files = manifest.GetProperty("files");
        Require(manifest.GetProperty("schema").GetInt32() == 1 &&
            manifest.GetProperty("layout").GetString() == "hub-core-v1" &&
            manifest.GetProperty("platform").GetString() == "windows-amd64" &&
            manifest.GetProperty("requires").EnumerateArray().Select(x => x.GetString())
                .Order().SequenceEqual(["hub-supervisor", "local-identity"]) &&
            files.EnumerateObject().Count() == CoreFiles.Length, error);
        foreach (var name in CoreFiles)
        {
            var file = Disk.Transfer(Disk.Child(source, name), null, name, work, "核对发布摘要");
            Require(file.Bytes > 0 && files.TryGetProperty(name, out var hash) && hash.GetString() == file.Sha256, error);
        }
        var channel = Vault.PreviewTag(release.Tag) ? "preview" : "stable";
        var build = Disk.Read<JsonElement>(Combine(source, "rf4ss-build.json"), 16384);
        var versions = Disk.Read<JsonElement>(Combine(source, "version.json"), 65536);
        Require(build.GetProperty("schema").GetInt32() == 1 && build.GetProperty("component").GetString() == "rf4ss" &&
            build.GetProperty("game").GetString() == release.GameVersion && build.GetProperty("channel").GetString() == channel &&
            build.GetProperty("version").GetString() == release.Tag && build.GetProperty("commit").GetString() == release.CoreCommit &&
            versions.GetProperty("schema").GetInt32() == 1 && versions.GetProperty(channel).GetProperty("version").GetString() == release.Tag, error);
        return VerifyHost(build, release, source, work);
    }

    internal static HostContract? VerifyStandalone(string source, ServerRelease rel, Work work)
    {
        foreach (var name in new[] { "bin/seed.exe", "bin/launcher.exe", "bin/join.json", "bin/admin.exe",
            "bin/gateway.exe", "bin/gameserver.exe", "server_data/static.sqlite3", "config.yaml" })
            Require(File.Exists(Disk.Child(source, name)), "服务端缺少 " + name);
        var identity = Combine(source, "rf4ss-build.json");
        HostContract? host = null;
        var sidecar = Combine(source, "rf4ss-compatibility.json");
        Require((rel.CoreCommit == null && rel.Host == null && !File.Exists(sidecar)) || File.Exists(identity), "服务构建信息与已验证的发布记录不一致。");
        if (File.Exists(identity))
        {
            var info = Disk.Read<JsonElement>(identity, 16384);
            Require(info.GetProperty("schema").GetInt32() == 1 && info.GetProperty("component").GetString() == "rf4ss" &&
                info.GetProperty("game").GetString() == rel.GameVersion && info.GetProperty("version").GetString() == rel.Tag &&
                info.GetProperty("channel").GetString() == (Vault.PreviewTag(rel.Tag) ? "preview" : "stable") &&
                info.GetProperty("commit").GetString() is {Length: >=7 and <=40} commit && commit.All(char.IsAsciiHexDigit) &&
                (rel.CoreCommit == null || commit == rel.CoreCommit),
                "服务构建信息与已验证的发布记录不一致。");
            host = VerifyHost(info, rel, source, work);
            if (File.Exists(sidecar))
            {
                var other = Contracts.ReleaseHost(Disk.Read<JsonElement>(sidecar, 65536), rel);
                Require(host == other, Contracts.Error);
            }
            else Require(rel.Manifest == null && host == null, Contracts.Error);
        }
        return host;
    }

    private static HostContract? VerifyHost(JsonElement build, ServerRelease release, string source, Work work)
    {
        if (!build.TryGetProperty("host_api", out _))
        {
            Require(release.Host == null && release.Manifest == null &&
                !build.TryGetProperty("capabilities", out _) && !build.TryGetProperty("resources", out _), Contracts.Error);
            return null;
        }
        var host = Contracts.ReleaseHost(build, release, embedded:true);
        Require(release.Host == null || release.Host == host, Contracts.Error);
        host.Resources!.Verify(source, work);
        return host;
    }
}
