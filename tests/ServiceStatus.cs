using System.Net;
using System.Text.Json;
using Rf4Hub;
using static Scenarios;
using static Rf4Hub.Guard;

internal sealed partial class Offline
{
    private sealed class ReadyProbe : HttpMessageHandler
    {
        public int FailingPort;
        public HashSet<int> Ports = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri!;
            if (!uri.IsLoopback || uri.AbsolutePath != "/readyz") throw new InvalidOperationException("unexpected probe");
            Ports.Add(uri.Port);
            return Task.FromResult(new HttpResponseMessage(uri.Port == FailingPort ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK));
        }
    }

    private static async Task CheckServiceStatus(Vault v, World world)
    {
        var pair = Vault.Fallback;
        var flags = Vault.ServerFlags(pair);
        Expect(flags.Contains("buildinfo.GitCommit=" + pair.Simulator + " ") &&
            flags.Contains("buildinfo.Version=" + pair.Stock[1..] + " ") &&
            flags.Contains("buildinfo.OverlayCommit=" + pair.Commit + " ") &&
            flags.EndsWith("buildinfo.OverlayAPI=" + pair.Api), "separate server and overlay linker values");
        Fails(() => Vault.ServerFlags(pair with { Commit = "invalid" }), "unverified build flags rejected");
        var stock = v.State.Package(world.Setup.ServerId);
        var enhanced = stock with { Id = NewId(), Kind = "enhanced", Version = pair.ServerVersion, Source = pair.Commit, ServerApi = pair.Api };
        v.State.Packages.Add(enhanced);
        try
        {
            var target = world with { Setup = world.Setup with { ServerId = enhanced.Id } };
            object Proc(string name, int pid, string? overlay, string state = "running", string? version = "0.1.13") => new {
                name, state, pid, running_build = new { version, commit = pair.Simulator, overlay_commit = overlay,
                    overlay_api = overlay == null ? null : pair.Api, source = "private-build-path" }
            };
            ControlSummary Read(World w, params object[] procs) => v.ProjectController(w, JsonSerializer.SerializeToUtf8Bytes(new {
                game_path = Configuration.GameExe(v.WorldPath(w.Id)), game_region = w.Setup.Region, admin_ready = true,
                admin_user = "private-operator", current_version = "0.1.6", launcher_build = new { version = "0.1.6", commit = "abc1111" }, procs
            }));
            var game = Proc("gameserver", 12, pair.Commit);
            var gate = Proc("gateway", 11, pair.Commit);
            var admin = Proc("admin", 13, pair.Commit);
            var snapshot = Read(target, game, gate, admin);
            Expect(snapshot.Installed == pair.ServerVersion && snapshot.InstalledOverlay == pair.Commit &&
                snapshot.InstalledApi == pair.Api && snapshot.AssistantVersion == "0.1.6" && snapshot.Assistant == "abc1111" &&
                snapshot.Running is { Version: "0.1.13" } running && running.Commit == pair.Simulator &&
                running.OverlayCommit == pair.Commit && running.OverlayApi == pair.Api &&
                !JsonSerializer.Serialize(snapshot, Disk.Json).Contains("private-"), "service identity excludes assistant, path and operator");
            var mixed = Read(target, game, gate, Proc("admin", 13, new string('9', 40)));
            Expect(mixed.Mixed && mixed.Running == null, "same simulator with different overlays is mixed");
            var missing = Read(target, gate, game, Proc("admin", 13, pair.Commit, "stopped"));
            Expect(missing.Running == null && missing.Services[2].OverlayCommit == "" && !missing.Mixed &&
                Read(target, gate, game).Running == null, "partial and stopped services cannot claim a release");
            var old = Read(world, Proc("gateway", 11, null), Proc("gameserver", 12, null), Proc("admin", 13, null));
            Expect(old.Running is { OverlayCommit: "", Version: "0.1.13" } && old.InstalledOverlay == "",
                "legacy service still reports its own version");
            Expect(Read(world, Proc("gateway", 11, null, version: null), game, admin).Running == null,
                "missing service identity never falls back to launcher or package");
            Fails(() => Read(target, game, gate, admin, admin), "duplicate service cannot count toward readiness");

            var probe = new ReadyProbe();
            using var client = new HttpClient(probe);
            HashSet<(int,int)> owners = [(9501,11), (9502,12), (9503,13)];
            Task<ControlSummary> Check(ControlSummary s) => Vault.CheckReadiness(s, owners, client, default);
            var all = await Check(snapshot);
            Expect(all.Ready && all.Services.All(p => p.Ready) && !(await Check(mixed)).Ready, "all three owned probes and matching builds required");
            probe.FailingPort = 9503;
            var busy = await Check(snapshot);
            Expect(!busy.Ready && !busy.AdminReady && busy.Services.Count(p => p.Ready) == 2,
                "running admin is not ready until its dependencies respond");
            probe.Ports.Clear();
            probe.FailingPort = 0;
            owners.Remove((9501,11));
            owners.Add((9501,99));
            var other = await Check(snapshot);
            Expect(!other.Ready && !other.Services.Single(p => p.Name == "gateway").Ready && !probe.Ports.Contains(9501),
                "do not probe another process on a reused port");
        }
        finally { v.State.Packages.Remove(enhanced); }
    }
}
