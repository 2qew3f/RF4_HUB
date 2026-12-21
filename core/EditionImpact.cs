namespace Rf4Hub;

// A draft can include unpublished package intents. This query never writes to
// the library. Before applying any change SetupPlanner checks the installed manifests.
public record ModNeeds(string Id, bool Client, bool Server, bool Required, string[] Dependencies);
public record EditionImpact(bool Client, bool Server, ModNeeds[] Mods)
{
    public string[] Disabled()
    {
        Require(Mods is { Length: <= 200 }, "方案内的 Mod 数量超过上限。");
        var disabled = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in Mods)
            if ((!Client && (m.Client || m.Required)) || (!Server && m.Server))
                disabled.Add(m.Id);
        int before;
        do
        {
            before = disabled.Count;
            foreach (var m in Mods)
                if (m.Dependencies.Any(disabled.Contains)) disabled.Add(m.Id);
        } while (disabled.Count != before);
        return [.. disabled];
    }
}
