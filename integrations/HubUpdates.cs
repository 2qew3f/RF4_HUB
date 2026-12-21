using System.Net;
using System.Text.RegularExpressions;

namespace Rf4Hub;

public sealed record HubUpdate(string Status, string Current, string Latest, DateTimeOffset CheckedAt,
    long Bytes = 0, string Digest = "", string Source = "");

/// Cached results are hints only. Always resolve a fresh release before installation.
public sealed partial class HubUpdates(string profile, string current)
{
    public const string Releases = "https://github.com/OpenFisherCommunity/RF4_HUB/releases";
    private const string Endpoint = "https://api.github.com/repos/OpenFisherCommunity/RF4_HUB/releases/latest";
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(10),
        MaxResponseContentBufferSize = 1 << 20
    };
    internal HttpClient Metadata { get; init; } = Client;
    public string Mirror { get; set; } = "";
    private readonly SemaphoreSlim gate = new(1,1);
    private readonly string cache = Combine(profile, "hub-update.json");

    private static Version? Parse(string? tag) =>
        tag is { Length: <= 36 } && Regex.IsMatch(tag, @"\Av?(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z") &&
        Version.TryParse(tag.TrimStart('v'), out var value) ? value : null;

    internal HubUpdate Inspect(HttpStatusCode status, string body)
    {
        HubUpdate Result(string code, string latest = "") =>
            new(code, current, latest, DateTimeOffset.UtcNow, Source: Mirror);
        if (status == HttpStatusCode.NotFound) return Result("unavailable");
        if (status is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests) return Result("limited");
        if (status != HttpStatusCode.OK || Parse(current) is not { } installed) return Result("failed");
        try
        {
            using var doc = JsonDocument.Parse(body);
            var release = doc.RootElement;
            if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean() ||
                Parse(release.GetProperty("tag_name").GetString()) is not { } latest)
                return Result("unavailable");
            if (latest <= installed) return Result(latest == installed ? "current" : "ahead", latest.ToString());
            var zip = HubPackage.Name(latest.ToString());
            var files = release.GetProperty("assets").EnumerateArray().Where(a =>
                a.GetProperty("name").GetString() == zip && a.GetProperty("state").GetString() == "uploaded").ToArray();
            long size = files.Length == 1 ? files[0].GetProperty("size").GetInt64() : 0;
            var digest = files.Length == 1 && files[0].TryGetProperty("digest", out var field) ? field.GetString() : null;
            return Result(size is > 0 and <= HubPackage.MaxZip ? "available" : "pending", latest.ToString())
                with { Bytes = size, Digest = digest ?? "" };
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return Result("failed");
        }
    }

    internal HubUpdate? Recent()
    {
        try
        {
            if (!File.Exists(cache)) return null;
            Disk.NoLinks(cache);
            var entry = Disk.Read<HubUpdate>(cache, 4096);
            var age = DateTimeOffset.UtcNow - entry.CheckedAt;
            var ttl = entry.Status is "available" or "pending" or "current" or "ahead"
                ? TimeSpan.FromHours(24) : TimeSpan.FromMinutes(15);
            if (entry.Current == current && age >= TimeSpan.Zero && age < ttl &&
                entry.Source == Mirror &&
                (entry.Latest == "" || Parse(entry.Latest) != null) &&
                (entry.Status != "available" || entry.Bytes is > 0 and <= HubPackage.MaxZip && Parse(entry.Latest) > Parse(current)) &&
                entry.Status is "available" or "pending" or "current" or "ahead" or "failed" or "limited" or "unavailable")
                return entry;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or HubError or JsonException) { }
        return null;
    }

    public async Task<HubUpdate> Check(bool manual)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!manual && Recent() is { } saved) return saved;
            HubUpdate result = new("failed", current, "", DateTimeOffset.UtcNow, Source: Mirror);
            foreach (var endpoint in GitHubSource.ApiUrls(Mirror, Endpoint))
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
                    request.Headers.UserAgent.ParseAdd("RF4-Hub");
                    request.Headers.Accept.ParseAdd("application/vnd.github+json");
                    using var response = await Metadata.SendAsync(request).ConfigureAwait(false);
                    result = Inspect(response.StatusCode, await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                    if (result.Status is "available" or "current" or "ahead" or "pending") break;
                }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException)
                {
                    result = new("failed", current, "", DateTimeOffset.UtcNow, Source: Mirror);
                }
            }
            try
            {
                Disk.NoLinks(cache);
                Disk.Write(cache, result);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or HubError) { }
            return result;
        }
        finally { gate.Release(); }
    }
}
