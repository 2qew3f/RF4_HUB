using System.Text.Json;
using System.Text.Json.Nodes;
using System.IO.Compression;
using Rf4Hub;
using static Scenarios;
using static Rf4Hub.Guard;
using static System.IO.Path;

internal sealed partial class Offline
{
    private void CheckCompatibility()
    {
        const string game = "4.0.25034";
        var host = new HostContract("1", game, new string('a', 40), ["request-hooks", "session-events", "future"]);
        var range = new CompatibilityRange(">=1 <2", game, ["request-hooks", "session-events"]);
        Expect(range.Matches(host) && range.Matches(host with { Commit=new string('b', 40) }), "different compatible commits and added capabilities");
        Expect(!range.Matches(host with { HostApi="2" }) && !range.Matches(host with { GameVersion="4.0.12345" }) &&
            !range.Matches(host with { Capabilities=["request-hooks"] }), "incompatible Host API, game and missing capabilities");
        foreach (var bad in new[] { "", "01", ">=1<2", "=>1", ">=2 <2", "1 2", "1000000", "1 ", "1  <2", "+1", "1.x" })
            Expect(!(range with { Rf4ssHostApi=bad }).Matches(host), "malformed Host API range is rejected");
        foreach (var valid in new[] { "1", "=1", ">=1 <2", "<=1" })
            Expect((range with { Rf4ssHostApi=valid }).Matches(host), "exact and bounded Host API requirements");
        Expect(range == range with { Capabilities=["session-events","request-hooks"] } &&
            !(range with { Capabilities=["request-hooks","request-hooks"] }).Valid, "capability set equality and duplicate rejection");
    }

    private void CheckInteropBundle()
    {
        const string game = Vault.GameVersion;
        var source = Combine(temp, "bad-interop");
        Directory.CreateDirectory(source);
        File.WriteAllText(Combine(source, InteropBundle.Manifest), "{\"schema\":1,\"component\":\"ofcm-interop\",\"target\":\"Interop\",\"platform\":\"win-x64\",\"gameVersion\":\"4.0.25034\",\"unityVersion\":\"2022.3.62f3\",\"bepInExVersion\":\"6.0.0-be.793+dbc82f0\",\"requiredInterop\":[\"UnityEngine.CoreModule.dll\"],\"files\":[]}");
        var zip = Combine(temp, "bad-interop.zip");
        ZipFile.CreateFromDirectory(source, zip);
        Fails(() => InteropBundle.Extract(zip, Combine(temp, "bad-stage"), new(), "4.0.25034"),
            "rejects an incomplete standalone interop archive");
        var actual = Environment.GetEnvironmentVariable("RF4HUB_INTEROP_ZIP");
        if (!string.IsNullOrWhiteSpace(actual) && File.Exists(actual))
        {
            using var v = new Vault(Combine(temp, "interop-real"));
            var root = InteropBundle.Extract(actual, Combine(v.Root, "staging"), new(), "4.0.25034");
            Expect(Directory.GetFiles(root, "*.dll").Length == 57 && InteropBundle.Runtime.Length == 57 &&
                !Directory.EnumerateFiles(v.Root, "global-metadata.dat", SearchOption.AllDirectories).Any() &&
                !Directory.EnumerateFiles(v.Root, "GameAssembly.dll", SearchOption.AllDirectories).Any(),
                "standalone interop package installs only the allow-listed assemblies");

            var tamperedRoot = Combine(temp, "interop-tampered");
            ZipFile.ExtractToDirectory(actual, tamperedRoot);
            File.WriteAllText(Combine(tamperedRoot, "unexpected.txt"), "must be rejected");
            var tampered = Combine(temp, "interop-tampered.zip");
            ZipFile.CreateFromDirectory(tamperedRoot, tampered);
            Fails(() => InteropBundle.Extract(tampered, Combine(temp, "tampered-stage"), new(), "4.0.25034"),
                "rejects files outside the standalone interop manifest");
            var original = JsonNode.Parse(File.ReadAllText(Combine(tamperedRoot, InteropBundle.Manifest)))!;
            void Reject(string label, Action<ZipArchive, JsonNode> change)
            {
                var copy = Combine(temp, NewId() + ".zip");
                File.Copy(actual, copy);
                using (var archive = ZipFile.Open(copy, ZipArchiveMode.Update))
                {
                    var json = original.DeepClone();
                    change(archive, json);
                    archive.GetEntry(InteropBundle.Manifest)!.Delete();
                    using var writer = new StreamWriter(archive.CreateEntry(InteropBundle.Manifest).Open());
                    writer.Write(json.ToJsonString());
                }
                Fails(() => InteropBundle.Extract(copy, Combine(temp, NewId()), new(), game, true), label);
            }
            static void Replace(ZipArchive archive, JsonNode json, string path, string body)
            {
                var entry = json["files"]!.AsArray().Single(f => (string?)f!["path"] == path)!;
                var bytes = System.Text.Encoding.UTF8.GetBytes(body);
                entry["sha256"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
                entry["bytes"] = bytes.Length;
                archive.GetEntry(path)?.Delete();
                using var stream = archive.CreateEntry(path).Open();
                stream.Write(bytes);
            }
            Reject("client rejects a different license even with a matching manifest", (z, j) => Replace(z, j, "LICENSE", "changed"));
            Reject("client checks PE identities of transitive dependencies", (z, j) =>
                Replace(z, j, "BepInEx/interop/UnityEngine.JSONSerializeModule.dll", "not a DLL"));
            Reject("a manifest cannot authorize an additional DLL", (z, j) =>
            {
                j["requiredInterop"]!.AsArray().Add("Other.dll");
                j["files"]!.AsArray().Add(new JsonObject { ["path"]="BepInEx/interop/Other.dll", ["component"]="interop" });
                Replace(z, j, "BepInEx/interop/Other.dll", "not allowed");
            });
            Reject("null assembly name is rejected cleanly", (_, j) => j["requiredInterop"]![0] = null);
            Reject("reject a missing transitive assembly", (z, _) => z.GetEntry("BepInEx/interop/UnityEngine.JSONSerializeModule.dll")!.Delete());
            Reject("reject duplicate ZIP entries", (z, _) => z.CreateEntry("LICENSE"));
            var wrapper = Combine(temp, "wrapped.zip");
            ZipFile.CreateFromDirectory(GetDirectoryName(GetDirectoryName(root)!)!, wrapper, CompressionLevel.Fastest, true);
            InteropBundle.Preview(wrapper, game, true);
            using (var archive = ZipFile.Open(wrapper, ZipArchiveMode.Update))
                archive.CreateEntry("outside.txt");
            Fails(() => InteropBundle.Preview(wrapper, game, true), "reject an extra sibling outside the archive wrapper");
        }
    }
}
