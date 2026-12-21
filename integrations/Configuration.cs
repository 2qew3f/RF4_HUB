using YamlDotNet.RepresentationModel;
using System.Security.Cryptography.X509Certificates;
namespace Rf4Hub;

internal static partial class Configuration
{
    internal static string AllowedApis(Package server) => server.ServerApi == Vault.WaterApi
        ? Vault.OfcmVersion + "," + Vault.WaterApi : Vault.OfcmVersion;

    public static YamlMappingNode Load(string path)
    {
        Disk.NoLinks(path);
        Require(new FileInfo(path).Length < 1 << 20, "服务端配置过大。");
        using var text = File.OpenText(path);
        var yaml = new YamlStream();
        yaml.Load(text);
        Require(yaml.Documents.Count == 1 && yaml.Documents[0].RootNode is YamlMappingNode, "服务端配置格式不支持。");
        return (YamlMappingNode)yaml.Documents[0].RootNode;
    }
    internal static YamlMappingNode CheckDataRoot(string server)
    {
        var config = Load(Combine(server, "config.yaml"));
        string db = Get(config, "sqlite", "path");
        Require(CI.Equals(Disk.Canonical(GetFullPath(db, server)), Combine(server, "data", "rf4server.db")),
            "存档使用自定义路径，请在 RF4 Hub 中确认并迁移到标准目录。");
        return config;
    }

    private static YamlMappingNode Section(YamlMappingNode root, string name)
    {
        if (!root.Children.TryGetValue(name, out var n))
            root.Children[name] = n = new YamlMappingNode();
        return n as YamlMappingNode ?? throw new HubError("服务端配置段格式错误：" + name);
    }
    public static string Get(YamlMappingNode root, string section, string key) =>
        Section(root, section).Children.TryGetValue(key, out var n) ? n.ToString() : "";
    private static void Set(YamlMappingNode section, string key, string value, bool literal = false)
    {
        var scalar = new YamlScalarNode(value);
        if (!literal)
            scalar.Style = YamlDotNet.Core.ScalarStyle.DoubleQuoted;
        section.Children[key] = scalar;
    }
    public static void Server(string template, string output, string game, Setup setup, bool enhanced, string allowedApis = Vault.OfcmVersion)
    {
        var root = Load(template);
        Set(Section(root, "log"), "level", setup.LogLevel);
        var launcher = Section(root, "launcher");
        Set(launcher, "game_path", game);
        Set(launcher, "game_region", setup.Region);
        Set(launcher, "hosts_switch", "false", true);
        Set(Section(root, "sqlite"), "path", "data/rf4server.db");
        Set(Section(root, "sqlite"), "static_path", "server_data/static.sqlite3");
        var gw = Section(root, "gateway");
        Set(gw, "region", setup.Region);
        foreach (var (key, val) in new Dictionary<string, string>{{"login_addr","127.0.0.1:443"},{"login_compat_addr","127.0.0.1:7515"},
            {"realtime_addr","127.0.0.1:9341"},{"advertise_host","127.0.0.1"},{"obs_addr","127.0.0.1:9501"},
            {"userid_map_file","data/gateway_ip_uids.json"},{"portal_addr",""}})
            Set(gw, key, val);
        Set(Section(gw, "tunnel"), "addr", "127.0.0.1:9401");
        Set(Section(Section(root, "game"), "tunnel"), "addr", "127.0.0.1:9401");
        Set(Section(root, "game"), "obs_addr", "127.0.0.1:9502");
        Set(Section(root, "admin"), "http_addr", "127.0.0.1:8080");
        Set(Section(root, "admin"), "obs_addr", "127.0.0.1:9503");
        if (enhanced)
        {
            var ofcm = Section(gw, "ofcm");
            Set(ofcm, "enabled", "true", true);
            Set(ofcm, "required", setup.Strict ? "true" : "false", true);
            Set(ofcm, "mods_directory", "ofcm-mods");
            Set(ofcm, "required_api_version", allowedApis);
            Set(ofcm, "required_game_version", "4.0.25034");
        }
        else gw.Children.Remove("ofcm");
        Directory.CreateDirectory(GetDirectoryName(output)!);
        using var writer = new StringWriter();
        new YamlStream(new YamlDocument(root)).Save(writer, false);
        File.WriteAllText(output, writer.ToString());
    }

    public static void CheckLocal(YamlMappingNode root, Setup setup, bool enhanced, string allowedApis = Vault.OfcmVersion)
    {
        foreach (var (section, field, expected) in new (string, string, string)[]{
            ("launcher","hosts_switch","false"),("launcher","game_region",setup.Region),
            ("gateway","login_addr","127.0.0.1:443"),("gateway","login_compat_addr","127.0.0.1:7515"),
            ("gateway","realtime_addr","127.0.0.1:9341"),("gateway","advertise_host","127.0.0.1"),
            ("gateway","obs_addr","127.0.0.1:9501"),("gateway","portal_addr",""),
            ("game","obs_addr","127.0.0.1:9502"),("admin","http_addr","127.0.0.1:8080"),
            ("admin","obs_addr","127.0.0.1:9503"),("sqlite","static_path","server_data/static.sqlite3"),
            ("gateway","userid_map_file","data/gateway_ip_uids.json")})
            Require(CI.Equals(Get(root, section, field), expected), "本机配置已变更：" + section + "." + field + "，请先修复文件。");
        var gatewayRegion = Get(root, "gateway", "region");
        Require(CI.Equals(gatewayRegion, setup.Region) || gatewayRegion == "" && CI.Equals(setup.Region, "CN"),
            "本机配置已变更：gateway.region，请先修复文件。");
        foreach (string section in new[] { "gateway", "game" })
            Require(Get(Section(root, section), "tunnel", "addr") == "127.0.0.1:9401", "本机服务连接地址已变化。");
        if (enhanced)
        {
            var gw = Section(root, "gateway");
            Require(Get(gw, "ofcm", "enabled") == "true" && Get(gw, "ofcm", "mods_directory") == "ofcm-mods" &&
                Get(gw, "ofcm", "required") == (setup.Strict ? "true" : "false") && Get(gw, "ofcm", "required_api_version") == allowedApis &&
                Get(gw, "ofcm", "required_game_version") == "4.0.25034", "增强服务端的 OFCM 配置与搭配不一致。");
        }
    }

    // Both launch and staged component switches may follow the same world after a move.
    internal static bool IsManagedClient(string world, string path) =>
        IsPathFullyQualified(path) && path.EndsWith(DirectorySeparatorChar +
            Combine("worlds", GetFileName(world), "client", "rf4_x64.exe"), StringComparison.OrdinalIgnoreCase);

    internal static void Rebase(string world, Setup setup, bool enhanced, string allowedApis = Vault.OfcmVersion)
    {
        var file = Combine(world, "server", "config.yaml");
        Disk.NoLinks(file);
        if (!File.Exists(file)) return;
        var yaml = Load(file);
        string old = Get(yaml, "launcher", "game_path");
        string target = GameExe(world);
        if (CI.Equals(old, target) || !IsManagedClient(world, old))
            return;
        CheckLocal(yaml, setup, enhanced, allowedApis);
        Set(Section(yaml, "launcher"), "game_path", target);
        string temp = file + "." + NewId() + ".tmp";
        try
        {
            using (var writer = File.CreateText(temp))
                new YamlStream(new YamlDocument(yaml)).Save(writer, false);
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
    public static string GameExe(string world) => Combine(world, "client", "rf4_x64.exe");
    public static string Db(string world) => Combine(world, "server", "data", "rf4server.db");
    public const string OfcmCfg = "client/BepInEx/config/community.ofcm.loader.cfg";
    internal static string ActiveCertificate(string world)
    {
        var identity=Combine(world,"hub-runtime","room","certs","server.crt");
        Disk.NoLinks(identity);
        return File.Exists(identity) ? identity : Combine(world,"server","certs","server.crt");
    }

    private static string Pin(string path)
    {
        Disk.NoLinks(path);
        using var cert=X509CertificateLoader.LoadCertificateFromFile(path);
        return cert.GetCertHashString(HashAlgorithmName.SHA256);
    }

    // Only migrate the known original pin. A different or edited pin requires explicit repair.
    internal static void BindClientIdentity(string world, string region = "CN")
    {
        var file=Disk.Child(world,OfcmCfg);
        Disk.NoLinks(file);
        CheckClient(world,true,region);
        var current=Pin(ActiveCertificate(world));
        var previous=Pin(Combine(world,"server","certs","server.crt"));
        if (CI.Equals(current,previous)) return;
        var text=File.ReadAllText(file);
        var updated=System.Text.RegularExpressions.Regex.Replace(text,
            @"(?im)^([ \t]*ServerCertificateSha256[ \t]*=[ \t]*)"+previous+@"(?=[ \t]*\r?$)",
            match=>match.Groups[1].Value+current);
        if (updated!=text)
        {
            var temp=file+"."+NewId()+".tmp";
            try
            {
                File.WriteAllText(temp,updated);
                Require(File.ReadAllText(file)==text,"框架配置已变化，请重新检查。");
                File.Move(temp,file,true);
            }
            finally { File.Delete(temp); }
        }
        CheckClient(world,true,region,requireActive:true);
    }

    public static void CheckClient(string world, bool enhanced, string region="CN", bool requireActive=false)
    {
        var file = Disk.Child(world, OfcmCfg);
        Disk.NoLinks(file);
        Require(File.Exists(file) && new FileInfo(file).Length <= 1 << 20, "客户端框架配置缺失或过大。");
        string section = "";
        Dictionary<string, string> values = new(CI);
        foreach (var line in File.ReadLines(file).Select(x => x.Trim()))
        {
            if (line.Length == 0 || line[0] is '#' or ';')
                continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1];
                continue;
            }
            var eq = line.IndexOf('=');
            if (eq < 1)
                continue;
            Require(values.TryAdd(section + "." + line[..eq].Trim(), line[(eq + 1)..].Trim()), "框架配置包含重复项。");
        }
        string Get(string key) => values.GetValueOrDefault(key, "");
        Require(CI.Equals(Get("General.Enabled"), "true") && Get("General.GameVersion") == "4.0.25034" &&
            CI.Equals(Get("General.ModsDirectory").Replace('\\', '/'), "Mods/OFCM") &&
            (Get("General.StartupRegion") == "" || CI.Equals(Get("General.StartupRegion"), region)) &&
            CI.Equals(Get("Negotiation.Enabled"), enhanced ? "true" : "false") &&
            Get("Negotiation.HandshakeUrl") == (enhanced ? "https://127.0.0.1/ofcm/v1/handshake" : "") &&
            CI.Equals(Get("Negotiation.AllowUntrustedServerCertificate"), "false"),
            "客户端 OFCM 运行位置或协商设置已变化，请修复文件。");
        if (!enhanced)
            return;
        var pin=Get("Negotiation.ServerCertificateSha256");
        Require(CI.Equals(pin,Pin(ActiveCertificate(world))) ||
            !requireActive && CI.Equals(pin,Pin(Combine(world,"server","certs","server.crt"))),
            "客户端绑定的本机证书与所选环境不一致。");
    }
    public static void Client(string output, string cert, bool enhanced, bool overlay, string region="CN")
    {
        Directory.CreateDirectory(GetDirectoryName(output)!);
        var pin = "";
        if (enhanced)
        {
            Require(File.Exists(cert), "增强服务端缺少本地证书，请检查完整包。");
            using var certificate = X509CertificateLoader.LoadCertificateFromFile(cert);
            pin = certificate.GetCertHashString(HashAlgorithmName.SHA256);
        }
        string url = enhanced ? "https://127.0.0.1/ofcm/v1/handshake" : "";
        File.WriteAllText(output, $"""
            [General]
            Enabled = true
            ModsDirectory = Mods\OFCM
            GameVersion = 4.0.25034
            StartupRegion = {region}

            [Ui]
            EnableDefaultOverlay = {(overlay ? "true" : "false")}

            [Negotiation]
            Enabled = {(enhanced ? "true" : "false")}
            HandshakeUrl = {url}
            AuthToken =
            TimeoutSeconds = 180
            PollMilliseconds = 500
            LogTokenCandidates = false
            ServerCertificateSha256 = {pin}
            AllowUntrustedServerCertificate = false

            """);
    }
}
