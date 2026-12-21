using System.Text.Json.Nodes;

namespace Rf4Hub;

// Writes only to the caller's stage. The live world path is used for configuration
// and for reading the files that must survive a component switch.
internal sealed class WorldDeployment(DeploymentPackages packages)
{
    internal (long Shared, long Private) StageNew(string folder, string target, Setup setup,
        BaseDeployment game, Work work, Action<string> stageProgress)
    {
        var shared = StageFiles(folder, target, setup, game, work);
        var data = Combine(folder, "server", "data");
        stageProgress(data);
        ItemBindings.UnpackBindings(data, folder, setup);
        return (shared, game.PrivateBytes(folder, shared));
    }

    // Repair reuses the same file layout, but keeps the active database in place.
    internal long StageFiles(string folder, string target, Setup setup, BaseDeployment game, Work work)
    {
        var server = packages.Get(setup.ServerId);
        var shared = game.Stage(folder, work);
        var service = Combine(folder, "server");
        packages.Deploy(server, service, work);
        if (setup.HasClient) StageFramework(Combine(folder, "client"), setup, work);
        Directory.CreateDirectory(Combine(service, "data"));
        StageConfiguration(folder, target, folder, setup, work);
        return shared;
    }

    internal void StageFramework(string game, Setup setup, Work work)
    {
        packages.Deploy(packages.Get(setup.FrameworkId), game, work);
        var cfg = Combine(game, "BepInEx", "config", "BepInEx.cfg");
        Directory.CreateDirectory(GetDirectoryName(cfg)!);
        File.WriteAllText(cfg, "[IL2CPP]\nUpdateInteropAssemblies = false\nUnityBaseLibrariesSource =\n");
    }

    internal void StageConfiguration(string stage, string target, string original, Setup setup, Work work)
    {
        var server = packages.Get(setup.ServerId);
        var enhanced = server.Kind == "enhanced";
        Configuration.Server(Combine(original, "server", "config.yaml"), Combine(stage, "server", "config.yaml"),
            Configuration.GameExe(target), setup, enhanced, Configuration.AllowedApis(server));
        var clientMods = Combine(stage, "client", "Mods", "OFCM");
        var serverMods = Disk.Child(stage, ServerModLayout.ModRoot);
        if (enhanced)
            Directory.CreateDirectory(serverMods);
        if (setup.HasClient)
        {
            var overlay = setup.Mods.Any(slot => slot.Enabled && packages.Get(slot.PackageId).Mod!.Client);
            Configuration.Client(Disk.Child(stage, Configuration.OfcmCfg), Combine(original, "server", "certs", "server.crt"),
                enhanced, overlay, setup.Region);
            Directory.CreateDirectory(clientMods);
        }
        foreach (var slot in setup.Mods.Where(x => x.Enabled))
        {
            var p = packages.Get(slot.PackageId);
            var mod = p.Mod!;
            if (mod.Client) StageMod(clientMods);
            if (mod.Server) StageMod(serverMods);

            void StageMod(string dest)
            {
                var folder = Disk.Child(dest, mod.Id);
                packages.Deploy(p, mod.ClientBundle ? Combine(stage, "client") : folder, work);
                if (!OverrideManifest(slot, mod)) return;
                var file = Combine(folder, "mod.json");
                var node = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
                Require(!File.Exists(Combine(folder, "ofcm-signature.json")) && !File.Exists(Combine(folder, "mod.sig")) &&
                    !File.Exists(Combine(folder, "mod.json.sig")), "签名包不能覆写清单，请保留作者设置。");
                UpdateManifest(node, slot);
                Disk.Write(file, node);
            }
        }
    }

    internal static bool OverrideManifest(Slot slot, ModInfo m) => slot.Settings is { Count: > 0 } || !m.DefaultEnabled;
    internal static void UpdateManifest(JsonObject node, Slot slot)
    {
        node["enabled"] = true;
        if (slot.Settings != null)
            foreach (var (key, value) in slot.Settings)
                node["settings"]![key] = value;
    }
}
