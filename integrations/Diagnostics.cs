namespace Rf4Hub;

// Persist only catalog identifiers and fixed classifications, never log fragments.
public record DiagnosticMod(string Id, string Version);
public record FindingSummary(string Source, string Code, string? ModId, string Severity, int Count, string? ExceptionType);
public record RunSummary(string Started, string Game, string Server, string Client, DiagnosticMod[] Mods,
    FindingSummary[] Findings, bool Partial);
public record DiagnosticUpdate(string WorldId, RunSummary[] Runs, bool Notify);

internal sealed class LogWatch
{
    private sealed class Cursor(string path, string name)
    {
        public readonly string Path = path, Name = name;
        public long Position;
        public string Pending = "";
    }

    internal readonly string Id;
    private readonly RunSummary session;
    private readonly List<FindingSummary> findings = [];
    private readonly Cursor[] server;
    private readonly Cursor bepin, player;
    private DateTime? game;
    private bool partial, dirty, notified;
    private long written;
    private const int Limit = 256 * 1024;

    internal LogWatch(string id, string root, string playerLog, RunSummary info)
    {
        Id = id;
        session = info;
        bepin = new(Combine(root, "client", "BepInEx", "LogOutput.log"), "LogOutput.log");
        player = new(playerLog, "Player.log");
        server = new[] { "launcher.log", "gameserver.log", "gateway.log", "admin.log" }
            .Select(name => new Cursor(Combine(root, "server", "logs", name), name)).ToArray();
        foreach (var file in server)
        {
            try
            {
                Disk.NoLinks(file.Path);
                if (File.Exists(file.Path)) file.Position = new FileInfo(file.Path).Length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or HubError)
            {
                file.Position = -1;
                partial = true;
            }
        }
    }

    private static readonly string[] ExceptionTypes = [
        "InvalidProgramException", "ReflectionTypeLoadException", "TypeLoadException", "FileNotFoundException",
        "NullReferenceException", "ArgumentException", "MissingMethodException", "InvalidOperationException",
        "DllNotFoundException", "BadImageFormatException", "IndexOutOfRangeException", "TimeoutException",
        "MissingFieldException", "NotSupportedException", "IOException", "UnauthorizedAccessException"
    ];

    private void Observe(string source, string line)
    {
        bool client = source == "LogOutput.log", unity = source == "Player.log";
        if (source == "launcher.log" && line.EndsWith("全部进程就绪", StringComparison.Ordinal))
        {
            if (findings.RemoveAll(x => x.Code == "seed") > 0) dirty = true;
            return;
        }
        bool error = client ? line.StartsWith("[Error", StringComparison.OrdinalIgnoreCase) ||
                              line.StartsWith("[Fatal", StringComparison.OrdinalIgnoreCase)
            : !unity && (line.Contains("level=ERROR") || line.Contains("level=FATAL") || line.StartsWith("panic:"));
        bool warning = client && line.StartsWith("[Warning", StringComparison.OrdinalIgnoreCase);
        if (client && !error && !warning && !line.Contains("OFCM content rejected by server:")) return;

        string? mod = null;
        string code;
        if (client && line.Contains("HarmonyX") && line.Contains("GetTypesFromAssembly") &&
            line.Contains("ReflectionTypeLoadException"))
            code = line.Contains("UnityEngine.CoreModule") ? "unity-types" : "assembly-types";
        else if ((unity || client) && line.Contains("OFCM native overlay failed:"))
        {
            error = true;
            code = line.Contains("InvalidProgramException") ? "overlay-il" : "overlay";
        }
        else if (client && (line.Contains("OFCM content rejected by server:") || line.Contains("OFCM negotiation setup failed:")))
            code = "negotiation";
        else if (client && line.Contains("OFCM failed to initialize:"))
            code = "framework";
        else if (unity && line.Contains("Steamworks not running"))
            code = "steam";
        else if (unity && line.Contains("Locale initialization failed"))
            code = "locale";
        else if (unity && (line.StartsWith("NullReferenceException:") || line.StartsWith("MissingMethodException:") ||
                           line.StartsWith("InvalidProgramException:") || line.StartsWith("TypeLoadException:") ||
                           line.StartsWith("Unhandled Exception:")))
        {
            error = true;
            code = "unity";
        }
        else if (source == "launcher.log" && (line.Contains("seed.exe 初始化失败:") || line.Contains("初始化失败: 表归属校验失败:")))
            code = "seed";
        else
        {
            if (!error && !warning) return;
            // Only accept an exact, enabled ID in a structured source position.
            // A stack frame or an ID mentioned in free text does not establish fault.
            int end = line.IndexOf(']');
            if (client && end > 0)
            {
                var body = line[(end + 1)..].TrimStart();
                var header = line[..end];
                var logger = header[(header.IndexOf(':') + 1)..].Trim();
                var prefix = body.IndexOf(']');
                var scope = body.StartsWith('[') && prefix > 1 ? body[1..prefix] : "";
                var detail = scope.Length > 0 ? body[(prefix + 1)..].TrimStart() : "";
                mod = session.Mods.FirstOrDefault(m => logger == m.Id ||
                    (logger == "OFCM" && (scope == m.Id || detail.StartsWith(m.Id + ": ", StringComparison.Ordinal))))?.Id;
            }
            else if (!client)
            {
                var m = System.Text.RegularExpressions.Regex.Match(line,
                    @"(?:^|\s)(?:mod_id|modId|mod)=""?([A-Za-z0-9_.-]+)""?(?:\s|$)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
                if (m.Success) mod = session.Mods.FirstOrDefault(x => x.Id == m.Groups[1].Value)?.Id;
            }
            if (warning && mod == null) return;
            code = mod != null ? "mod" : client ? "client" : "server";
        }
        string severity = error || code is "steam" or "locale" or "negotiation" or "framework" or "seed" ? "error" : "warning";
        var type = ExceptionTypes.FirstOrDefault(t => line.Contains(t, StringComparison.Ordinal));
        int index = findings.FindIndex(x => x.Source == source && x.Code == code && x.ModId == mod && x.Severity == severity && x.ExceptionType == type);
        if (index >= 0) findings[index] = findings[index] with { Count = findings[index].Count + 1 };
        else if (findings.Count < 32) findings.Add(new(source, code, mod, severity, 1, type));
        else partial = true;
        dirty = true;
    }

    private void Read(Cursor file, DateTime? since, bool final)
    {
        try
        {
            if (!File.Exists(file.Path)) return;
            Disk.NoLinks(file.Path);
            if (since.HasValue && File.GetLastWriteTimeUtc(file.Path) < since.Value)
            {
                file.Position = new FileInfo(file.Path).Length;
                file.Pending = "";
                return;
            }
            using var stream = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long end = stream.Length;
            if (file.Position < 0) { file.Position = end; return; }
            if (end < file.Position) { file.Position = 0; file.Pending = ""; partial = true; }
            bool skip = end - file.Position > Limit;
            if (skip) { file.Position = end - Limit; file.Pending = ""; partial = true; }
            if (file.Position == end && !final) return;
            stream.Position = file.Position;
            var bytes = new byte[end - file.Position];
            stream.ReadExactly(bytes);
            file.Position = end;
            var lines = (file.Pending + Encoding.UTF8.GetString(bytes)).Split('\n');
            file.Pending = !final && lines[^1].Length <= 8192 ? lines[^1] : "";
            for (int i = skip ? 1 : 0; i < lines.Length - (final ? 0 : 1); i++)
            {
                if (lines[i].Length > 8192) { partial = true; continue; }
                Observe(file.Name, lines[i].TrimEnd('\r'));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or HubError)
        {
            partial = true;
        }
    }

    internal RunSummary? Sample(DateTime? since, bool exclusive, bool final, bool ready)
    {
        foreach (var file in server) Read(file, null, final);
        if (ready && findings.RemoveAll(x => x.Code == "seed") > 0) dirty = true;
        if (!notified && findings.Count == 0) dirty = false;
        if (since != null && game != since)
        {
            game = since;
            foreach (var file in new[] { player, bepin })
            {
                file.Position = 0;
                file.Pending = "";
            }
        }
        if (game != null)
        {
            if (session.Client.Length > 0) Read(bepin, game, final || since == null);
            if (exclusive) Read(player, game, final || since == null);
            else partial = true;
            if (since == null) game = null;
        }
        if (!dirty || (!final && written > 0 && Environment.TickCount64 - written < 15000)) return null;
        return session with { Findings = findings.OrderBy(x => x.Severity).ToArray(), Partial = partial };
    }

    internal bool Saved()
    {
        dirty = false;
        written = Environment.TickCount64;
        if (notified || findings.Count == 0) return false;
        notified = true;
        return true;
    }
}

public sealed partial class Vault
{
    private readonly object diagnosticLock = new();
    private LogWatch? watch;
    private string DiagnosticPath(string id) => Combine(WorldPath(id), "diagnostics.json");

    public RunSummary[] Diagnostics(string id)
    {
        try
        {
            var path = DiagnosticPath(id);
            Disk.NoLinks(path);
            return File.Exists(path) ? Disk.Read<RunSummary[]>(path, 1 << 20) : [];
        }
        catch (Exception ex) when (ex is IOException or HubError or UnauthorizedAccessException or JsonException) { return []; }
    }

    private void BeginDiagnostics(World world)
    {
        lock (diagnosticLock)
        {
            var setup = world.Setup;
            var mods = setup.Mods.Where(s => s.Enabled).Select(s => State.Package(s.PackageId).Mod!)
                .Select(m => new DiagnosticMod(m.Id, m.Version)).ToArray();
            var info = new RunSummary(Now(), State.Base(setup.BaseId).Version, State.Package(setup.ServerId).Version,
                setup.HasClient ? State.Package(setup.FrameworkId).Version : "", mods, [], false);
            watch = new(world.Id, WorldPath(world.Id), UnityLog, info);
        }
    }

    public DiagnosticUpdate? CaptureDiagnostics(LiveState current)
    {
        lock (diagnosticLock)
        {
            try
            {
                bool final = watch != null && watch.Id != current.WorldId;
                if (watch == null && current.WorldId is { } id)
                    BeginDiagnostics(State.World(id));
                if (watch == null) return null;
                var previous = watch;
                if (final) watch = null;
                var report = previous.Sample(final ? null : current.GameSince,
                    current.ExclusiveGame && (!final || current.WorldId == null), final, !final && current.Ready);
                if (report == null) return null;
                var path = DiagnosticPath(previous.Id);
                Disk.NoLinks(path);
                if (!Directory.Exists(GetDirectoryName(path))) return null;
                var runs = Diagnostics(previous.Id).Where(r => r.Started != report.Started);
                if (report.Findings.Length > 0) runs = runs.Prepend(report);
                var recent = runs.Take(3).ToArray();
                Disk.Write(path, recent);
                return new(previous.Id, recent, previous.Saved());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HubError or JsonException)
            {
                return null; // A locked log must never prevent launching or stopping.
            }
        }
    }
}
