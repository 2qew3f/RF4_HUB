using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Rf4Hub;

public sealed partial class HubUpdates
{
    private static readonly HttpClient Transfers = new(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false })
        { Timeout=Timeout.InfiniteTimeSpan };
    internal HttpClient Transfer { get; init; } = Transfers;
    internal static bool AssetHost(Uri u) => u.IsAbsoluteUri && u.Scheme=="https" && u.IsDefaultPort && u.UserInfo=="" &&
        u.Host is "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com";

    private async Task Fetch(string tag, string file, Stream target, long size, Work work, string expectedSha = "")
    {
        var official = new Uri($"{Releases}/download/{tag}/{file}").AbsoluteUri;
        Exception? last = null;
        foreach (var candidate in GitHubSource.DownloadUrls(Mirror, official))
        {
            try
            {
                await FetchUrl(candidate, target, size, work);
                if (expectedSha.Length > 0)
                {
                    Require(target.CanSeek, "更新包校验失败。");
                    target.Position = 0;
                    var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(target, work.Token));
                    target.Position = 0;
                    Require(CI.Equals(actual, expectedSha), "更新包校验失败。");
                }
                return;
            }
            catch (Exception e) when (!work.Token.IsCancellationRequested &&
                e is HubError or HttpRequestException or IOException or OperationCanceledException)
            {
                last = e;
                if (target.CanSeek) { target.SetLength(0); target.Position = 0; }
            }
        }
        throw last as HubError ?? new HubError("更新下载地址无效。");
    }

    private async Task<string> FetchSidecar(string tag, string name, long size, Work work, string expectedSha = "")
    {
        var official = new Uri($"{Releases}/download/{tag}/{name}.sha256").AbsoluteUri;
        Exception? last = null;
        foreach (var candidate in GitHubSource.DownloadUrls(Mirror, official))
        {
            try
            {
                using var data = new MemoryStream();
                await FetchUrl(candidate, data, size, work);
                var parsed = Checksum(Encoding.ASCII.GetString(data.ToArray()), name);
                if (expectedSha.Length > 0 && !CI.Equals(parsed, expectedSha))
                    throw new HubError("缺少匹配的 SHA-256 校验信息。");
                return parsed;
            }
            catch (Exception e) when (!work.Token.IsCancellationRequested &&
                e is HubError or HttpRequestException or IOException or OperationCanceledException)
            {
                last = e;
            }
        }
        throw last as HubError ?? new HubError("缺少匹配的 SHA-256 校验信息。");
    }

    private async Task FetchUrl(string candidate, Stream target, long size, Work work)
    {
        var url = new Uri(candidate);
        for (int redirect=0; redirect<=4; redirect++)
        {
            Require(redirect == 0 ? AssetHost(url) || GitHubSource.SafeRedirect(url) : GitHubSource.SafeRedirect(url),
                "更新下载地址无效。");
            using var request = new HttpRequestMessage(HttpMethod.Get,url);
            request.Headers.UserAgent.ParseAdd("RF4-Hub");
            using var connect = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
            connect.CancelAfter(TimeSpan.FromSeconds(20));
            using var response = await Transfer.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,connect.Token);
            connect.CancelAfter(Timeout.InfiniteTimeSpan);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is {} next)
            {
                url = new Uri(url,next);
                continue;
            }
            response.EnsureSuccessStatusCode();
            Require(response.StatusCode == HttpStatusCode.OK &&
                (response.Content.Headers.ContentLength is not {} length || length==size), "更新包大小不匹配。");
            using var input = await response.Content.ReadAsStreamAsync(work.Token);
            await Copy(input,target,size,work);
            return;
        }
        throw new HubError("更新下载地址无效。");
    }

    internal static async Task Copy(Stream input, Stream output, long size, Work work)
    {
        var buffer = new byte[131072];
        long done = 0;
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
        while (true)
        {
            idle.CancelAfter(TimeSpan.FromSeconds(35));
            int count = await input.ReadAsync(buffer,idle.Token);
            if (count == 0) break;
            done += count;
            Require(done <= size,"更新包大小不匹配。");
            await output.WriteAsync(buffer.AsMemory(0,count),work.Token);
            work.Report("获取 Hub 更新包",done,size);
        }
        Require(done==size,"更新包大小不匹配。");
    }

    internal static string Checksum(string text, string name)
    {
        var parts = text.Trim().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        Require(parts.Length is 1 or 2 && Regex.IsMatch(parts[0],@"\A[0-9a-fA-F]{64}\z") &&
            (parts.Length==1 || parts[1].TrimStart('*')==name),"缺少匹配的 SHA-256 校验信息。");
        return parts[0].ToLowerInvariant();
    }

    private async Task<(string Tag,long Size,string Hash)> Resolve(string version,Work work,string expectedSha="")
    {
        foreach (var endpoint in GitHubSource.ApiUrls(Mirror, Endpoint))
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get,endpoint);
                request.Headers.UserAgent.ParseAdd("RF4-Hub");
                request.Headers.Accept.ParseAdd("application/vnd.github+json");
                using var response = await Metadata.SendAsync(request,work.Token);
                var body = await response.Content.ReadAsStringAsync(work.Token);
                var info = Inspect(response.StatusCode,body);
                if (info.Status!="available" || info.Latest!=version) continue;
                using var doc = JsonDocument.Parse(body);
                var release = doc.RootElement;
                var tag = release.GetProperty("tag_name").GetString()!;
                var assets = release.GetProperty("assets").EnumerateArray().ToArray();
                var name = HubPackage.Name(version);
                var zip = assets.Single(a=>a.GetProperty("name").GetString()==name);
                if (zip.TryGetProperty("digest",out var digest) && digest.GetString() is { Length: > 0 } sha)
                {
                    Require(sha.StartsWith("sha256:",StringComparison.Ordinal) && sha.Length==71,"缺少匹配的 SHA-256 校验信息。");
                    return (tag,info.Bytes,Checksum(sha[7..],name));
                }
                var sidecar = assets.FirstOrDefault(a=>a.GetProperty("name").GetString()==name+".sha256" &&
                    a.GetProperty("state").GetString()=="uploaded");
                Require(sidecar.ValueKind==JsonValueKind.Object && sidecar.GetProperty("size").GetInt64() is >0 and <=512,
                    "缺少匹配的 SHA-256 校验信息。");
                var hash = await FetchSidecar(tag,name,sidecar.GetProperty("size").GetInt64(),work,expectedSha);
                return (tag,info.Bytes,hash);
            }
            catch (Exception e) when (!work.Token.IsCancellationRequested &&
                e is HttpRequestException or IOException or OperationCanceledException or HubError or
                    JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                // Try the configured mirror after an official API failure.
            }
        }
        throw new HubError("正式版已变化，请重新检查更新。");
    }

    // Never consult the daily cache for the final decision to replace files.
    public async Task<bool> StillPublished(string version,string hash,HubUpdate? lookup=null)
    {
        if (hash.Length!=64) return false;
        if (lookup!=null)
        {
            if (lookup.Status!="available" || lookup.Latest!=version) return false;
            if (!string.IsNullOrEmpty(lookup.Digest)) return CI.Equals(lookup.Digest,"sha256:"+hash);
        }
        try
        {
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var release=await Resolve(version,new Work(null,stop.Token),hash).ConfigureAwait(false);
            return CI.Equals(release.Hash,hash);
        }
        catch (Exception e) when (e is HubError or HttpRequestException or OperationCanceledException or IOException or
            InvalidOperationException or JsonException or KeyNotFoundException or FormatException) { return false; }
    }

    public string LocalVersion(string path)
    {
        var match = Regex.Match(GetFileName(path),@"\ARF4-Hub-Desktop-v([0-9.]+)-win-x64\.zip\z");
        Require(match.Success && Parse(match.Groups[1].Value) is {} next && Parse(current) is {} old && next > old,
            "请选择版本更高的 Hub 便携包。");
        return match.Groups[1].Value;
    }

    public async Task<HubPackage> Prepare(string root, string version, string? local, Work work)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
        cancel.CancelAfter(TimeSpan.FromMinutes(12));
        var transfer = new Work((p)=>work.Report(p.Stage,p.Done,p.Total,p.Item),cancel.Token);
        string tag="", hash;
        long size;
        var name = HubPackage.Name(version);
        work.Report("核对发布信息");
        if (local != null)
        {
            Require(LocalVersion(Disk.Input(local))==version,"请选择版本更高的 Hub 便携包。");
            size = new FileInfo(local).Length;
            var check = local + ".sha256";
            Disk.NoLinks(check);
            Require(File.Exists(check) && new FileInfo(check).Length <= 512,"缺少匹配的 SHA-256 校验信息。");
            hash = Checksum(File.ReadAllText(check),name);
        }
        else
        {
            work.RequireInternet();
            (tag,size,hash) = await Resolve(version,transfer);
        }
        Require(size is > 0 and <= HubPackage.MaxZip,"更新包大小不匹配。");
        Disk.Space(root,size + new FileInfo(Combine(root,"RF4Hub.exe")).Length);
        var stage = HubPackage.Create(root,version);
        try
        {
            using (var output = new FileStream(stage.Zip,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            {
                if (local != null)
                {
                    using var input = File.OpenRead(local);
                    await Copy(input,output,size,transfer);
                }
                else await Fetch(tag,name,output,size,transfer,hash);
                output.Flush(true);
            }
            work.Report("校验 Hub 更新包");
            stage.Unpack(hash,work);
            if (local==null) stage.PublishedSha=hash;
            File.Delete(stage.Zip);
            return stage;
        }
        catch
        {
            stage.Discard();
            throw;
        }
    }
}
