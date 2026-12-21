using System.IO.Compression;
using System.Text.Json;
using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal sealed partial class Offline
{
    private sealed class ServerListing : HttpMessageHandler
    {
        public string Json = "";
        public Dictionary<long, string> Files = [];
        public Dictionary<string, string> Downloads = new(StringComparer.Ordinal);
        public List<string> Requested = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var url = request.RequestUri!;
            if (Downloads.TryGetValue(url.AbsoluteUri, out var path))
            {
                Expect(url.Scheme == "https" && url.Host == "github.com" &&
                    url.AbsolutePath.StartsWith("/OpenFisherCommunity/OFCM/releases/download/", StringComparison.Ordinal) &&
                    request.Method == HttpMethod.Get && request.Headers.Range == null,
                    "only the selected release may supply an uncached component");
                Requested.Add(GetFileName(path));
                return Task.FromResult(new HttpResponseMessage { Content = new StreamContent(File.OpenRead(path)) });
            }
            Expect(url.Host == "api.github.com", "server requests stay on the release API");
            HttpContent content = url.AbsolutePath.EndsWith("/releases", StringComparison.Ordinal)
                ? new StringContent(Json) : new StreamContent(File.OpenRead(Files[long.Parse(url.Segments[^1])]));
            return Task.FromResult(new HttpResponseMessage { Content = content });
        }
    }

    private sealed class RecoveryFeed(byte[] valid) : HttpMessageHandler
    {
        public int Attempts;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Attempts++;
            if (Attempts == 1)
            {
                Expect(request.Headers.Range?.Ranges.Single().From == 8, "resume at the local offset");
                var bad = new ByteArrayContent(new byte[valid.Length-8]);
                bad.Headers.ContentRange = new(8,valid.Length-1,valid.Length);
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.PartialContent) { Content=bad });
            }
            Expect(request.Headers.Range == null, "damaged partial is discarded before retry");
            return Task.FromResult(new HttpResponseMessage { Content=new ByteArrayContent(valid) });
        }
    }

    private void CheckServerReleases()
    {
        using var feed = new ServerListing();
        using var client = new HttpClient(feed);
        using var v = new Vault(Combine(temp, "server-catalog")) { ServerFeed = client };
        const string notes = "支持客户端版本：4.0.25034";
        // Optional local outputs exercise the same flow with both real rf4ss build scripts.
        (string Tag, string Body) PackageFor(long id, string tag, string variable)
        {
            var path = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrEmpty(path))
            {
                feed.Files[id] = path;
                return (GetFileName(path)["rf4_server_simulator-".Length..^"-windows-amd64.zip".Length],
                    File.ReadAllText(Combine(GetDirectoryName(path)!, "release-notes.md")));
            }
            var file = feed.Files[id] = Combine(temp, "server-fixtures", tag + ".zip");
            ServerFixture(file);
            using var zip = ZipFile.Open(file, ZipArchiveMode.Update);
            zip.CreateEntry("bundle/" + tag + ".txt");
            return (tag, notes);
        }
        var stable = PackageFor(1, "v8.9.10", "RF4HUB_TEST_STABLE_ZIP");
        var preview = PackageFor(2, "preview-20261218T103000Z-abcdef0", "RF4HUB_TEST_PREVIEW_ZIP");
        var hashes = feed.Files.ToDictionary(x => x.Key, x => "sha256:" + Disk.Sha(x.Value));
        object Entry(string tag, bool prerelease, long id, string body = notes, bool draft = false,
            string? digest = null, string? name = null) => new {
            tag_name = tag, prerelease, draft, body,
            assets = new[] { new { id, digest = digest ?? hashes[id], size = new FileInfo(feed.Files[id]).Length,
                name = name ?? $"rf4_server_simulator-{tag}-windows-amd64.zip" } }
        };
        feed.Json = JsonSerializer.Serialize(new[] {
            Entry(stable.Tag, false, 1, stable.Body), Entry(preview.Tag, true, 2, preview.Body),
            Entry("preview-20261218T103000Z-1234567", false, 1), Entry("v8.9.11", true, 2),
            Entry("preview-20260230T103000Z-abcdef0", true, 2), Entry("preview-bad", true, 2),
            Entry("v8.9.12", false, 1, ""), Entry("v8.9.13", false, 1, draft:true),
            Entry("v8.9.14", false, 1, digest:""), Entry("v8.9.15", false, 1, name:"other.zip")
        });
        v.State.Releases.Clear();
        var session = new HubSession(v, p => p, "test", false, "");
        void Check(bool preview) => session.Execute("refresh", JsonSerializer.SerializeToElement(new { preview }),
            new()).GetAwaiter().GetResult();
        Check(false);
        Expect(v.State.Releases.Single().Tag == stable.Tag, "stable refresh ignores preview and invalid assets");
        Fails(() => v.ImportServer(feed.Files[2], new()), "unlisted preview cannot be imported");
        Check(true);
        Check(false);
        v.Reload();
        Expect(v.State.Releases.Select(x => x.Tag).SequenceEqual([stable.Tag, preview.Tag]),
            "explicit preview refresh persists and keeps stable first");
        foreach (var r in v.State.Releases.ToArray())
        {
            var path = feed.Files[r.AssetId];
            var installed = v.Download(r.Tag, new()).GetAwaiter().GetResult();
            Expect(installed.Version == r.Tag && v.ImportServer(path, new(internet:false)).Id == installed.Id,
                "verified download and offline reimport agree for " + r.Tag);
            var damaged = Combine(temp, "damaged-release.zip");
            File.Copy(path, damaged, true);
            using (var file = File.OpenWrite(damaged)) file.WriteByte(0);
            Fails(() => v.ImportServer(damaged, new()), "reject same-length modified ZIP");
        }
        using var recovery = new RecoveryFeed(File.ReadAllBytes(feed.Files[1]));
        using var recoveryClient = new HttpClient(recovery);
        using var retry = new Vault(Combine(temp,"retry-server")) { ServerFeed=recoveryClient };
        var release = v.State.Releases.First();
        retry.State.Releases.Add(release);
        File.WriteAllBytes(Combine(retry.Root,"downloads",release.Sha256+".part"), new byte[8]);
        Expect(retry.Download(release.Tag,new()).GetAwaiter().GetResult().Version == release.Tag && recovery.Attempts == 2,
            "corrupt resume restarts cleanly and imports only verified bytes");
        feed.Json = JsonSerializer.Serialize(new[] { Entry(preview.Tag, true, 2, digest:hashes[1]) });
        Fails(() => Check(true), "known preview digest cannot change");
        Expect("sha256:" + v.State.Releases.Last().Sha256 == hashes[2], "failed refresh preserves trusted digest");

        var localZip = Combine(temp, "local-unlisted-release.zip");
        ServerFixture(localZip);
        using (var archive = ZipFile.Open(localZip, ZipArchiveMode.Update))
        {
            var entry = archive.CreateEntry("bundle/rf4ss-build.json");
            using var writer = new StreamWriter(entry.Open());
            writer.Write(JsonSerializer.Serialize(new
            {
                schema = 1, component = "rf4ss", channel = "stable", game = "4.0.25034",
                version = "v8.9.99", commit = new string('a', 40)
            }));
        }
        using var localVault = new Vault(Combine(temp, "local-unlisted-vault"));
        localVault.State.Releases.Clear();
        var localInstalled = localVault.ImportServer(localZip, new(internet: false));
        Expect(localInstalled.Version == "v8.9.99" && localVault.State.Releases.Any(x =>
                x.Tag == "v8.9.99" && x.Sha256 == Disk.Sha(localZip)),
            "unlisted local RF4SS ReleaseZip is identified from its build metadata");
    }
}
