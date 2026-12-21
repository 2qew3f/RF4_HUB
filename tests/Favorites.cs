using System.Text.Json;
using Rf4Hub;
using static Scenarios;
using static Rf4Hub.Guard;
using static System.IO.Path;

internal sealed partial class Offline
{
    private void CheckFavorites(Vault v, World local)
    {
        if (!OperatingSystem.IsWindows()) return;
        string key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        string secret = "测试 password & < > " + NewId();
        const string host = "192.168.3.4:1443";
        string Save(string address, string pin, string password, string id = "", string user = "alice", bool clear = false) =>
            v.SaveFavorite(id, "Lake", "", address, pin, user, password, clear);
        Fails(() => Save("8.8.8.8:443", key, secret), "favorite rejects public target");
        Fails(() => Save("127.0.0.1:443", key, secret), "favorite cannot target local service");
        Fails(() => Save("192.168.3.4:65536", key, secret), "favorite rejects invalid port");
        Fails(() => Save(host, key+"|token", secret), "favorite cannot store an invitation as key");
        Fails(() => Save(host, "", secret), "remembered password requires room identity");
        var first = Save(host, key, secret);
        var second = Save("10.1.2.3:443", "", "", user:"");
        var localId = v.SaveFavorite("", "", local.Id, "", "", "solo", secret, false);
        var list = FavoriteVault.Read(v.FavoritePath);
        Expect(list.Count == 3 && list.Single(x => x.Id == first).Password == secret, "DPAPI restores multiple profiles");
        Expect(!Disk.Inside(v.Root,v.FavoritePath) && !File.ReadAllText(v.FavoritePath).Contains("alice") &&
            !JsonSerializer.Serialize(v.FavoriteList(),Disk.Json).Contains(secret.Split(' ')[^1]) &&
            !JsonSerializer.Serialize(v.State,Disk.Json).Contains("alice"), "favorite secrets stay outside public state");
        Expect(v.SoloLogin(local.Id)?.Account == "solo" && v.SoloLogin(NewId()) == null,
            "solo login is scoped to one world");
        var cmd = Vault.FavoriteCommand(list.Single(x => x.Id == first));
        Expect(cmd.ArgumentList.SequenceEqual(new[]{"--server",host,"--config-key",key}) &&
            !cmd.Environment.Values.Contains(secret), "locked favorite target without credentials in arguments or environment");
        if (Environment.GetEnvironmentVariable("RF4HUB_TEST_JOIN_EXE") is { Length: > 0 } helper)
        {
            var probe = new System.Diagnostics.ProcessStartInfo(helper) { UseShellExecute = false, CreateNoWindow = true };
            probe.ArgumentList.Add("-test.run=^TestHubFavoritePipe$");
            probe.ArgumentList.Add("--server");
            probe.ArgumentList.Add(host);
            probe.ArgumentList.Add("--config-key");
            probe.ArgumentList.Add(key);
            probe.Environment["RF4_HUB_MANAGED"] = "1";
            probe.Environment["RF4_HUB_SURFACE"] = "lan";
            probe.Environment["RF4_HUB_TEST_PIPE"] = "1";
            probe.Environment["RF4_HUB_TEST_KEY"] = key;
            using var process = Vault.StartLoginProcess(probe, new SavedLogin { Id = first, Server = host,
                Account = "alice", Password = "管道测试 & < >", Key = key, Name = "fixture", World = "" });
            Expect(process.WaitForExit(15000) && process.ExitCode == 0, "real Hub to join.exe pipe");
        }
        Fails(() => Vault.FavoriteCommand(v.SoloLogin(local.Id)!), "solo secret cannot be sent to a guest");
        Fails(() => Save("192.168.3.5:443", key, "", first), "password cannot follow changed address");
        Fails(() => Save(host, key, "", first, "bob"), "password cannot follow changed account");
        Fails(() => Save(host, Convert.ToBase64String(new byte[32]), "", first), "password cannot follow changed key");
        Save(host, key, "", first);
        Expect(FavoriteVault.Read(v.FavoritePath).Single(x => x.Id == first).Password == secret, "rename keeps password");
        Save(host, key, "", first, clear:true);
        Expect(FavoriteVault.Read(v.FavoritePath).Single(x => x.Id == first).Password == "", "forget password");
        v.DeleteFavorite(first);
        v.DeleteFavorite(second);
        var encrypted = Disk.Read<byte[]>(v.FavoritePath);
        encrypted[^1] ^= 1;
        Disk.Write(v.FavoritePath,encrypted);
        Fails(() => v.FavoriteList(), "modified DPAPI data rejected");
        encrypted[^1] ^= 1;
        Disk.Write(v.FavoritePath,encrypted);
        v.DeleteFavorite(localId);
        Expect(!File.Exists(v.FavoritePath), "last favorite removes encrypted store");
    }
}
