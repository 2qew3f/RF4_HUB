namespace Rf4Hub;

internal static class ModBundle
{
    internal static string Root(ModInfo m) => "Mods/OFCM/" + m.Id;
    internal static bool IsCompanion(string path)
    {
        var parts = path.Split('/');
        return (parts.Length >= 3 && parts[0] == "Tools" && !CI.Equals(parts[1], "ofcm")) ||
            (parts.Length >= 4 && parts[0] == "BepInEx" && parts[1] == "plugins" && !CI.Equals(parts[2],"OFCM"));
    }
}
