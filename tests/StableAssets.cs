using System.Net;
using System.Text.Json;
using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private void CheckStableAssets()
    {
        const string repo = "OpenFisherCommunity/rf4_server_simulator";
        const string api = "https://api.github.com/repos/" + repo + "/releases?per_page=100";
        const string asset = "https://github.com/" + repo + "/releases/latest/download/rf4ss-compatibility.json";
        const string tag = "v9.9.5", game = "4.0.25034";
        var commit = new string('a', 40);
        var hash = new string('b', 64);
        var zip = $"RF4SS-Core-{tag}-game-{game}-{commit}.zip";
        var download = $"https://github.com/{repo}/releases/download/{tag}/{zip}";
        string Manifest(string channel) => JsonSerializer.Serialize(new
        {
            schema = 1, component = "rf4ss", hostApi = "1", gameVersion = game, version = tag,
            commit, channel, capabilities = new[] { "session-events" },
            resources = new Dictionary<string, string> { [ServerResources.Database] = hash, [ServerResources.Catalog] = hash }
        });
        using var feed = new MirrorFeed();
        using var client = new HttpClient(feed);
        using var vault = new Vault(Combine(temp, "stable-assets")) { ServerFeed = client };
        vault.State.Releases.Clear();
        feed.Status[api] = HttpStatusCode.Forbidden;
        feed.Texts[asset] = Manifest("stable");
        feed.Texts[download + ".sha256"] = hash + "  " + zip + "\n";
        feed.Files[download] = new byte[100];
        void Refresh() => vault.Releases(new()).GetAwaiter().GetResult();
        Refresh();
        var found = vault.State.Releases.Single();
        Expect(found.Tag == tag && found.Host?.Commit == commit && found.Bytes == 100 && found.Sha256 == hash &&
            found.AssetId == 0 && feed.Methods.Single(m => m.Url == download).Method == HttpMethod.Head,
            "GitHub REST quota fallback verifies the latest stable contract and sidecar without downloading the ZIP");
        var prior = vault.State.StableCheckedAt;
        feed.Texts[download + ".sha256"] = hash + "  wrong.zip\n";
        Fails(Refresh, "mismatched sidecar filename is rejected");
        feed.Texts[download + ".sha256"] = new string('d', 64) + "  " + zip + "\n";
        Fails(Refresh, "sidecar cannot replace a previously verified digest");
        feed.Texts[asset] = Manifest("preview");
        Fails(Refresh, "the latest stable asset cannot select a preview");
        Expect(vault.State.StableCheckedAt == prior && vault.State.Releases.Single() == found,
            "failed asset fallback preserves cached identity and freshness");
        feed.Texts[asset] = Manifest("stable");
        feed.Texts[download + ".sha256"] = hash + "  " + zip + "\n";
        feed.Status.Clear();
        feed.Texts[api] = "[]";
        Refresh();
        Expect(vault.State.Releases.Single() == found, "a first page containing no stable builds can still find the latest release");
        feed.Texts[api] = JsonSerializer.Serialize(new[] { new { tag_name = tag, draft = false, prerelease = false,
            assets = new[] { new { id = 1, name = zip, size = 100, digest = "sha256:" + new string('c', 64) } } } });
        feed.Requested.Clear();
        Fails(Refresh, "a conflicting API digest cannot be hidden by asset fallback");
        Expect(feed.Requested.SequenceEqual([api]), "metadata conflict stops before the alternate path");
        feed.Status[api] = HttpStatusCode.TooManyRequests;
        feed.Requested.Clear();
        Fails(() => vault.Releases(new(), true).GetAwaiter().GetResult(), "preview checks do not use stable assets");
        Expect(feed.Requested.SequenceEqual([api]), "explicit preview stays isolated from latest stable");
    }
}
