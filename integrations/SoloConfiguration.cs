using YamlDotNet.RepresentationModel;

namespace Rf4Hub;

// RF4SS loads defaults before applying YAML. The gateway's fallback player and the
// administrator live outside /api/accounts. Never send their passwords to WebView.
internal static partial class Configuration
{
    internal sealed record LocalAccounts(string Player, string Admin, bool DefaultPlayer, bool DefaultAdmin);

    private static string Credential(YamlMappingNode root, string section, string key, string fallback)
    {
        if (!Section(root, section).Children.TryGetValue(key, out var node)) return fallback;
        Require(node is YamlScalarNode, "无法读取本地账号配置。");
        return ((YamlScalarNode)node).Value ?? "";
    }

    internal static LocalAccounts Accounts(string path)
    {
        var yaml = Load(path);
        var player = Credential(yaml, "gateway", "login_account", "player");
        var password = Credential(yaml, "gateway", "login_password", "player123");
        var admin = Credential(yaml, "admin", "username", "admin");
        var secret = Credential(yaml, "admin", "password", "admin123");
        if (string.IsNullOrWhiteSpace(admin)) (admin, secret) = ("admin", "admin123");
        return new(password == "" ? "" : player, admin, player == "player" && password == "player123",
            admin == "admin" && secret == "admin123");
    }

    internal static bool HasDefaultPlayer(string path)
    {
        try { return Accounts(path).DefaultPlayer; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HubError or YamlDotNet.Core.YamlException)
        { return false; }
    }

    // During repair keep only the four credential fields. Other settings may be
    // why this world needs repair. Missing or damaged YAML still permits repair.
    internal static void PreserveAccounts(string original, string replacement)
    {
        Disk.NoLinks(original);
        if (!File.Exists(original)) return;
        YamlMappingNode prior;
        try { prior = Load(original); }
        catch (Exception ex) when (ex is HubError or YamlDotNet.Core.YamlException) { return; }
        var next = Load(replacement);
        foreach (var (section, key) in new[] { ("admin", "username"), ("admin", "password"),
            ("gateway", "login_account"), ("gateway", "login_password") })
        {
            if (prior.Children.TryGetValue(section, out var parent) && parent is YamlMappingNode map &&
                map.Children.TryGetValue(key, out var node) && node is YamlScalarNode scalar)
                Set(Section(next, section), key, scalar.Value ?? "");
        }
        using var writer = File.CreateText(replacement);
        new YamlStream(new YamlDocument(next)).Save(writer, false);
    }

    internal static void ChangePassword(string path, string expected, bool admin, string password, Action verify)
    {
        Disk.NoLinks(path);
        var yaml = Load(path);
        var section = admin ? "admin" : "gateway";
        var key = admin ? "password" : "login_password";
        var settings = Section(yaml, section);
        if (admin && string.IsNullOrWhiteSpace(Get(yaml, section, "username")))
            Set(settings, "username", "admin");
        Set(settings, key, password);
        var tmp = path + "." + NewId() + ".tmp";
        try
        {
            using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(file))
                new YamlStream(new YamlDocument(yaml)).Save(writer, false);
            Require(Get(Load(tmp), section, key) == password, "无法写入本地账号配置。");
            verify();
            Disk.NoLinks(path);
            Require(Disk.Sha(path) == expected, "本地配置已变化，请重启本地服务后重试。");
            File.Replace(tmp, path, null);
        }
        finally { File.Delete(tmp); }
    }
}
