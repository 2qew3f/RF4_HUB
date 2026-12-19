using System.Text.Json;
using System.IO.Compression;
using Rf4Hub;
using static Scenarios;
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
            Expect(Directory.GetFiles(root, "*.dll").Length == 13 &&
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
        }
    }
}
