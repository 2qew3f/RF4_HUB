using System.Text.RegularExpressions;

namespace Rf4Hub;

// A Host API is a positive integer, not a release tag or an OFCM API version.
// Terms are intersected; an exact integer is equivalent to "=N".
public sealed record CompatibilityRange(string Rf4ssHostApi, string GameVersion, string[] Capabilities)
{
    internal static bool Names(string[]? names) => names is { Length: > 0 and <= 128 } &&
        names.All(n => n is { Length: > 0 and <= 64 } && Regex.IsMatch(n, @"\A[a-z][a-z0-9-]*\z")) &&
        names.Distinct(StringComparer.Ordinal).Count() == names.Length;

    private bool Limits(out int min, out int max)
    {
        min = 1;
        max = 999999;
        if (Rf4ssHostApi is not { Length: > 0 and <= 71 }) return false;
        var terms = Rf4ssHostApi.Split(' ');
        if (terms.Length > 8) return false;
        foreach (var term in terms)
        {
            var match = Regex.Match(term, @"\A(>=|<=|>|<|=)?([1-9][0-9]{0,5})\z");
            if (!match.Success) return false;
            var n = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            switch (match.Groups[1].Value)
            {
                case ">=": min = Math.Max(min, n); break;
                case "<=": max = Math.Min(max, n); break;
                case ">": min = Math.Max(min, n + 1); break;
                case "<": max = Math.Min(max, n - 1); break;
                default: min = Math.Max(min, n); max = Math.Min(max, n); break;
            }
        }
        return min <= max;
    }

    internal bool Valid => Names(Capabilities) && Limits(out _, out _);
    public bool Matches(HostContract? host) => host is { Valid:true } && GameVersion == host.GameVersion &&
        Names(Capabilities) && Limits(out var min, out var max) && int.TryParse(host.HostApi, out var actual) &&
        actual >= min && actual <= max && Capabilities.All(name => host.Capabilities.Contains(name, StringComparer.Ordinal));
    public bool Equals(CompatibilityRange? other) => other != null && Rf4ssHostApi == other.Rf4ssHostApi &&
        GameVersion == other.GameVersion && Capabilities.Order(StringComparer.Ordinal).SequenceEqual(other.Capabilities.Order(StringComparer.Ordinal));
    public override int GetHashCode() => HashCode.Combine(Rf4ssHostApi, GameVersion);
}

public sealed record ServerResources(string Static, string Parts)
{
    internal const string Database = "server_data/static.sqlite3", Catalog = "server_data/compat_parts.json";
    internal static bool Digest(string? text) => text is { Length:64 } && Regex.IsMatch(text, @"\A[0-9a-f]{64}\z");
    internal bool Valid => Digest(Static) && Digest(Parts);
    internal static ServerResources Read(JsonElement json)
    {
        Require(json.ValueKind == JsonValueKind.Object && json.EnumerateObject().Count() == 2, Contracts.Error);
        var result = new ServerResources(json.GetProperty(Database).GetString()!, json.GetProperty(Catalog).GetString()!);
        Require(result.Valid, Contracts.Error);
        return result;
    }
    internal void Verify(string root, Work work)
    {
        foreach (var (path, hash) in new[] { (Database, Static), (Catalog, Parts) })
        {
            var source = Disk.Child(root, path);
            Disk.NoLinks(source);
            Require(File.Exists(source) && Disk.Transfer(source, null, path, work, "核对发布摘要").Sha256 == hash,
                "服务端静态资源与增强包不匹配。请重新选择服务端版本。");
        }
    }
}

public sealed record HostContract(string HostApi, string GameVersion, string Commit, string[] Capabilities,
    ServerResources? Resources = null)
{
    internal bool Valid => Vault.HashId(Commit) && HostApi is { Length: >= 1 and <= 6 } && Regex.IsMatch(HostApi, @"\A[1-9][0-9]*\z") &&
        GameVersion is { Length: <= 32 } && Regex.IsMatch(GameVersion, @"\A4\.[0-9]+\.[0-9]{4,6}\z") &&
        CompatibilityRange.Names(Capabilities) && (Resources == null || Resources.Valid);
    public bool Equals(HostContract? other) => other != null && HostApi == other.HostApi && GameVersion == other.GameVersion &&
        Commit == other.Commit && Resources == other.Resources &&
        Capabilities.Order(StringComparer.Ordinal).SequenceEqual(other.Capabilities.Order(StringComparer.Ordinal));
    public override int GetHashCode() => HashCode.Combine(HostApi, GameVersion, Commit, Resources);
}

// Preserve the chosen resource package separately from the compiled server identity.
public sealed record ServerPair(string ResourceTag, string ResourceDigest, string Simulator, string Overlay,
    string ServerSha256, string ManifestSha256);

internal static class Contracts
{
    internal const string Error = "兼容信息无效或与发布包不一致，请重新检查版本。";
    internal static JsonDocument Parse(ReadOnlyMemory<byte> bytes) =>
        JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 12 });
    private static string[] Capabilities(JsonElement data) =>
        data.GetProperty("capabilities").EnumerateArray().Select(x => x.GetString()!).ToArray();

    internal static CompatibilityRange Requirements(JsonElement data, string game, string api)
    {
        var requires = data.GetProperty("requires");
        var range = new CompatibilityRange(requires.GetProperty("rf4ssHostApi").GetString()!,
            requires.GetProperty("gameVersion").GetString()!, Capabilities(data));
        Require(data.GetProperty("schema").GetInt32() == 1 && data.GetProperty("component").GetString() == "ofcm" &&
            data.GetProperty("apiVersion").GetString() == api && data.GetProperty("gameVersion").GetString() == game &&
            range.GameVersion == game && range.Valid, Error);
        return range;
    }

    internal static HostContract Host(JsonElement data, string? sourceCommit = null, bool embedded = false)
    {
        Require(data.GetProperty("schema").GetInt32() == 1 && data.GetProperty("component").GetString() == "rf4ss", Error);
        var host = new HostContract(data.GetProperty(embedded ? "host_api" : "hostApi").GetString()!,
            data.GetProperty(embedded ? "game" : "gameVersion").GetString()!,
            sourceCommit ?? data.GetProperty("commit").GetString()!, Capabilities(data),
            sourceCommit != null ? null : ServerResources.Read(data.GetProperty("resources")));
        Require(host.Valid, Error);
        return host;
    }

    internal static HostContract ReleaseHost(JsonElement data, ServerRelease release, bool embedded = false)
    {
        var host = Host(data, embedded:embedded);
        Require(host.GameVersion == release.GameVersion && (release.CoreCommit == null || host.Commit == release.CoreCommit) &&
            data.GetProperty("version").GetString() == release.Tag &&
            data.GetProperty("channel").GetString() == (Vault.PreviewTag(release.Tag) ? "preview" : "stable") &&
            (!Vault.PreviewTag(release.Tag) || host.Commit.StartsWith(release.Tag[^7..], StringComparison.Ordinal)), Error);
        return host;
    }

    internal static async Task<JsonDocument> Download(HttpClient client, string repoApi, OfcmFile file, CancellationToken token,
        string mirror = "", bool mirrorFirst = false)
    {
        Require(OfcmRelease.Valid(file) && file.Bytes <= 65536, Error);
        Exception? last = null;
        foreach (var url in GitHubSource.ApiUrls(mirror, repoApi + "releases/assets/" + file.Id, mirrorFirst))
        {
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
            attempt.CancelAfter(TimeSpan.FromSeconds(12));
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.UserAgent.ParseAdd("RF4-Hub");
                request.Headers.Accept.ParseAdd("application/octet-stream");
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, attempt.Token);
                response.EnsureSuccessStatusCode();
                Require(response.Content.Headers.ContentLength is not long length || length == file.Bytes, Error);
                await using var stream = await response.Content.ReadAsStreamAsync(attempt.Token);
                var bytes = new byte[file.Bytes];
                try { await stream.ReadExactlyAsync(bytes, attempt.Token); }
                catch (EndOfStreamException) { throw new HubError(Error); }
                Require(await stream.ReadAsync(new byte[1], attempt.Token) == 0 &&
                    Convert.ToHexStringLower(SHA256.HashData(bytes)) == file.Sha256, Error);
                return Parse(bytes);
            }
            catch (Exception e) when (!token.IsCancellationRequested &&
                e is HttpRequestException or IOException or TaskCanceledException or HubError or JsonException)
            {
                last = e;
            }
        }
        throw last as HubError ?? new HubError(Error);
    }
}
