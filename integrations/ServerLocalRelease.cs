using System.IO.Compression;
using System.Text.Json;

namespace Rf4Hub;

internal static class ServerLocalRelease
{
    internal static ServerRelease? Read(string zip, Work work, string? sha = null)
    {
        ZipArchive opened;
        try { opened = ZipFile.OpenRead(zip); }
        catch (Exception e) when (e is InvalidDataException or IOException) { return null; }
        using var archive = opened;
        if (archive.Entries.Count is 0 or > 20000) return null;
        var names = archive.Entries.Select(e => e.FullName.Replace('\\', '/')).ToArray();
        var builds = archive.Entries.Where(e => e.Name.Equals("rf4ss-build.json", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (builds.Length == 0) return null;
        var core = names.Contains("rf4ss-core.json", StringComparer.Ordinal);
        var matches = new List<(ZipArchiveEntry Entry, string Prefix)>();
        foreach (var entry in builds)
        {
            var entryName = entry.FullName.Replace('\\', '/');
            var prefix = entryName[..^"rf4ss-build.json".Length];
            if (core ? prefix.Length == 0 : names.Contains(prefix + "bin/launcher.exe", StringComparer.Ordinal))
                matches.Add((entry, prefix));
        }
        Require(matches.Count <= 1, "服务包包含多个构建清单，无法识别。");
        ZipArchiveEntry? build = matches.Count == 1 ? matches[0].Entry : null;
        var buildPrefix = matches.Count == 1 ? matches[0].Prefix : "";
        if (build == null && builds.Length == 1)
        {
            build = builds[0];
            buildPrefix = build.FullName.Replace('\\', '/')[..^"rf4ss-build.json".Length];
        }
        Require(build != null, "服务包包含多个构建清单，无法识别。");
        Require(build.Length is > 0 and <= 16384, "本地服务包构建信息无效。");
        try
        {
            using var input = build.Open();
            using var doc = JsonDocument.Parse(input, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 12 });
            var data = doc.RootElement;
            Require(data.GetProperty("schema").GetInt32() == 1 &&
                data.GetProperty("component").GetString() == "rf4ss", "本地服务包构建信息无效。");
            var game = data.GetProperty("game").GetString() ?? "";
            var tag = data.GetProperty("version").GetString() ?? "";
            var channel = data.GetProperty("channel").GetString() ?? "";
            var commit = data.GetProperty("commit").GetString() ?? "";
            var preview = Vault.PreviewTag(tag);
            Require(game == Vault.GameVersion && Vault.ValidServerTag(tag, preview) &&
                channel == (preview ? "preview" : "stable") &&
                commit.Length is >= 7 and <= 40 && commit.All(char.IsAsciiHexDigit) &&
                (!core || Vault.HashId(commit)), "本地服务包构建信息无效。");
            var size = new FileInfo(zip).Length;
            var name = core
                ? $"RF4SS-Core-{tag}-game-{game}-{commit}.zip"
                : $"rf4_server_simulator-{tag}-windows-amd64.zip";
            var release = new ServerRelease(tag, game, name, size, sha ?? Disk.Sha(zip), CoreCommit: core ? commit : null);
            var sidecar = !core && names.Contains(buildPrefix + "rf4ss-compatibility.json", StringComparer.Ordinal);
            if (data.TryGetProperty("host_api", out _) && (core || sidecar))
                release = release with { Host = Contracts.ReleaseHost(data, release, embedded: true) };
            return release;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or KeyNotFoundException or
            InvalidOperationException or FormatException or OverflowException)
        {
            throw new HubError("本地服务包构建信息无效。");
        }
    }
}
