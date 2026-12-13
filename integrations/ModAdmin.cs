using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
namespace Rf4Hub;

public record ModStatus(int Total, int Enabled, bool RestartRequired, int Warnings);

public sealed partial class Vault
{
    public const string ModAdminPage = "https://127.0.0.1/ofcm/admin";
    public const string ModAdminApi = "https://127.0.0.1/ofcm/v1/admin/";

    public string ModCertificate(string id)
    {
        Require(State.Package(State.World(id).Setup.ServerId).Kind == "enhanced", "此环境使用纯净版服务端。");
        var path = Combine(WorldPath(id), "server", "certs", "server.crt");
        Disk.NoLinks(path);
        using var cert = X509CertificateLoader.LoadCertificateFromFile(path);
        return cert.GetCertHashString(HashAlgorithmName.SHA256);
    }

    // No raw admin payload crosses the Hub bridge: it contains local paths, user IDs and log details.
    internal static ModStatus ProjectStatus(JsonElement data)
    {
        var mods = data.GetProperty("mods");
        var total = 0;
        var enabled = 0;
        if (mods.ValueKind != JsonValueKind.Null)
            foreach (var mod in mods.EnumerateArray())
            {
                total++;
                if (mod.GetProperty("enabled").GetBoolean()) enabled++;
            }
        return new(total, enabled, data.GetProperty("restartRequired").GetBoolean(),
            data.TryGetProperty("warnings", out var warnings) && warnings.ValueKind == JsonValueKind.Array ?
            warnings.GetArrayLength() : 0);
    }

    private async Task<ModStatus?> ReadModStatus(string id, CancellationToken token)
    {
        try
        {
            var pin = ModCertificate(id);
            using var http = new HttpClient(new HttpClientHandler
            {
                UseProxy = false, UseCookies = false, AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
                    cert?.GetCertHashString(HashAlgorithmName.SHA256) == pin
            }) { Timeout = TimeSpan.FromSeconds(3), MaxResponseContentBufferSize = 4 << 20 };
            using var response = await http.GetAsync(ModAdminApi + "status", token);
            if (response.StatusCode != HttpStatusCode.OK) return null;
            using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
            return ProjectStatus(doc.RootElement);
        }
        catch (Exception e) when (!token.IsCancellationRequested && e is IOException or HttpRequestException or
            TaskCanceledException or InvalidOperationException or CryptographicException or JsonException or
            KeyNotFoundException or HubError or UnauthorizedAccessException)
        {
            return null; // An unavailable extension must not hide the standard control center.
        }
    }
}
