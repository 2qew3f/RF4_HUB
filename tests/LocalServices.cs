using System.Diagnostics;
using System.Net.NetworkInformation;
using Rf4Hub;
using static Scenarios;
using static System.IO.Path;

internal static class LocalServices
{
    private static Process Launch(string server, string name)
    {
        var info = new ProcessStartInfo(Combine(server, "bin", name + ".exe"))
        {
            WorkingDirectory = server,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("RF4_", StringComparison.OrdinalIgnoreCase)).ToArray())
            info.Environment.Remove(key);
        var p = Process.Start(info)!;
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is { } line && (line.Contains("hub.local.server") || line.Contains("fixture.json")))
                Console.Error.WriteLine(line);
        };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        return p;
    }
    private static async Task Stop(Process? p)
    {
        if (p == null)
            return;
        if (!p.HasExited)
        {
            p.Kill();
            await p.WaitForExitAsync();
        }
        p.Dispose();
    }
    private static async Task Listen(Process p, int port)
    {
        for (int i = 0; i < 180; i++)
        {
            if (p.HasExited)
                throw new Exception(p.StartInfo.FileName + " exited " + p.ExitCode);
            if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x => x.Port == port))
                return;
            await Task.Delay(150);
        }
        throw new Exception("Local test port did not open: " + port);
    }
    internal static async Task Check(Vault v, World w)
    {
        var root = v.WorldPath(w.Id);
        var server = Combine(root, "server");
        var file = Combine(server, "config.yaml");
        var cfg = File.ReadAllText(file);
        var ports = new Dictionary<int, int>();
        string test = cfg;
        foreach (var port in new[] { 443, 7515, 9341, 9401, 9501, 9502, 9503, 8080 })
        {
            int free = Handoff.FreePort();
            while (ports.ContainsValue(free))
                free = Handoff.FreePort();
            ports[port] = free;
            test = test.Replace("127.0.0.1:" + port + "\"", "127.0.0.1:" + free + "\"");
        }
        test = test.Replace("advertise_port: 9341", "advertise_port: " + ports[9341]);
        if (!File.Exists(Configuration.Db(root)))
            Seed(server);
        File.WriteAllText(file, test);
        Process? gateway = null, game = null;
        try
        {
            game = Launch(server, "gameserver");
            await Listen(game, ports[9401]);
            gateway = Launch(server, "gateway");
            await Listen(gateway, ports[443]);
            await Listen(gateway, ports[9341]);
            Expect(!game.HasExited && !gateway.HasExited, "isolated services ready: " + w.Name);
            await DryLogin(v, w, ports[443]);
        }
        finally
        {
            await Stop(gateway);
            await Stop(game);
            File.WriteAllText(file, cfg);
        }
    }
    private static async Task DryLogin(Vault v, World w, int port)
    {
        var login = v.LoginCommand(w);
        var address = "127.0.0.1:" + port;
        login.ArgumentList[1] = address;
        login.ArgumentList.Add("--config-url");
        login.ArgumentList.Add("https://" + address + "/.well-known/rf4-join.json");
        login.ArgumentList.Add("--dry-run");
        login.CreateNoWindow = true;
        login.WindowStyle = ProcessWindowStyle.Hidden;
        login.RedirectStandardOutput = login.RedirectStandardError = true;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var p = Process.Start(login)!;
        try
        {
            var output = p.StandardOutput.ReadToEndAsync();
            var errors = p.StandardError.ReadToEndAsync();
            await p.WaitForExitAsync(timeout.Token);
            var text = await output + await errors;
            Expect(p.ExitCode == 0, "RF4 Hub login dry run completes");
            Expect(text.Contains("game=" + Configuration.GameExe(v.WorldPath(w.Id)), StringComparison.OrdinalIgnoreCase), "login uses selected client: " + w.Name);
        }
        finally { await Stop(p); }
    }
}
