using System.Text.RegularExpressions;

namespace Rf4Hub;

public sealed partial class Vault
{
    // Integrated RF4SS packages carry this small manifest beside the Hub
    // executable. Registering the bundled server at startup means a player can
    // use the package immediately, without first opening the release browser or
    // importing a ZIP by hand.
    private void RegisterBundledDistribution()
    {
        var manifestPath = Combine(AppContext.BaseDirectory, "rf4ss-distribution.json");
        if (!File.Exists(manifestPath))
            return;

        try
        {
            var manifest = Disk.Read<JsonElement>(manifestPath, 64 << 10);
            Require(manifest.GetProperty("schema").GetInt32() == 1 &&
                manifest.GetProperty("component").GetString() == "rf4ss-distribution",
                "整合包清单格式无法识别。");

            var channel = manifest.GetProperty("channel").GetString() ?? "";
            var flavor = manifest.GetProperty("flavor").GetString() ?? "";
            var game = manifest.GetProperty("gameVersion").GetString() ?? "";
            var tag = manifest.GetProperty("serverTag").GetString() ?? "";
            var asset = manifest.GetProperty("serverAsset").GetString() ?? "";
            var digest = manifest.GetProperty("serverSha256").GetString() ?? "";
            Require(channel is "stable" or "preview" && flavor is "hub" or "hub-mod" &&
                game == GameVersion && ValidBundledTag(tag, channel) &&
                Regex.IsMatch(asset, @"\Arf4_server_simulator-(?:v\d+\.\d+\.\d+|preview-\d{8}T\d{6}Z-[0-9a-f]{7})-windows-amd64\.zip\z") &&
                Regex.IsMatch(digest, @"\A[0-9a-f]{64}\z"),
                "整合包服务端清单无效。");

            var archive = Disk.Child(BundleFolder, asset);
            Disk.NoLinks(archive);
            if (!File.Exists(archive))
                return;
            var bytes = new FileInfo(archive).Length;
            Require(bytes is > 0 and <= 512L << 20, "整合包服务端大小无效。");

            var existing = State.Releases.Find(x => x.Tag == tag);
            if (existing != null)
            {
                // A release tag is immutable. Keep a previously verified entry
                // when its metadata agrees, and never replace it silently.
                Require(existing.GameVersion == game && existing.Name == asset &&
                    existing.Bytes == bytes && existing.Sha256 == digest,
                    "整合包服务端与已收录发布版本不一致。");
                return;
            }

            State.Releases.Add(new ServerRelease(tag, game, asset, bytes, digest));
            State.Releases.Sort((a, b) => string.CompareOrdinal(b.Tag, a.Tag));
            Commit("识别整合包服务端", tag);
        }
        catch (Exception e) when (e is IOException or JsonException or HubError or
            KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            // A manually copied Hub folder may contain an incomplete manifest.
            // Leave the normal release/catalog flow available instead of making
            // the desktop entry point unusable.
        }
    }

    private static bool ValidBundledTag(string tag, string channel) =>
        channel == "stable"
            ? Regex.IsMatch(tag, @"\Av\d+\.\d+\.\d+\z")
            : Regex.IsMatch(tag, @"\Apreview-\d{8}T\d{6}Z-[0-9a-f]{7}\z");
}
