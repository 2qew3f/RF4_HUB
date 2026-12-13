namespace Rf4Hub;

// Stable action identifiers; captions, icons and placement belong to the frontend.
public sealed record EnvironmentActions(string Status, string Primary, bool Current, bool Panel)
{
    public static Dictionary<string, EnvironmentActions> For(Library library, LiveState live)
    {
        var bases = library.Bases.ToDictionary(x => x.Id);
        var local = library.Bases.Where(x => x.Healthy && x.Channel == Standalone.Channel && x.Proof == "package")
            .Select(x => x.Version).ToHashSet();
        return library.Worlds.ToDictionary(w => w.Id, w =>
        {
            var b = bases.GetValueOrDefault(w.Setup.BaseId);
            return Resolve(w, b, b != null && local.Contains(b.Version), live);
        });
    }

    internal static EnvironmentActions Resolve(World world, ClientBase? game, bool canCopy, LiveState live)
    {
        bool running = world.Id == live.WorldId;
        EnvironmentActions State(string status, string primary) =>
            new(status, primary, running, running && !string.IsNullOrEmpty(live.Panel));
        if (world.Archived && !running) return State("archived", "unarchive");
        if (running && live.Status == "game")
            return live.Launching ? State("launching", "progress") : State("game", "returnGame");
        if (running && live.Status == "joining") return State("joining", "focusLogin");
        if (!running && game?.Healthy != true) return State("fault", "checkFiles");
        if (game?.Channel != Standalone.Channel || game.Proof != "package")
            return State("legacy", canCopy ? "copy" : "addGame");
        if (running)
        {
            if (live.Ready) return State("ready", "login");
            return State(live.Status == "service" ? "partial" : "waiting",
                string.IsNullOrEmpty(live.Panel) ? "inspect" : "startService");
        }
        if (!string.IsNullOrEmpty(world.Problem)) return State("fault", "diagnose");
        if (live.Busy) return State("busy", "blocked");
        return State("idle", world.LastRun == null ? "start" : "resume");
    }
}
