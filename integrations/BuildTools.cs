using System.Diagnostics;
using static Rf4Hub.BuildTools;

namespace Rf4Hub;

internal sealed class BuildTools(string root)
{
    internal sealed record Tool(string Name, string File, string Entry, string Url, long Bytes, string Sha256);
    internal static readonly Tool GoTool = new("Go 1.27.3","go1.27.3.windows-amd64.zip","go/bin/go.exe",
        "https://go.dev/dl/go1.27.3.windows-amd64.zip",79010309,
        "f26081f438319757f8a1b46d7d0b2c5ec7583d4038e485e0aa725cfde7885fff");
    internal static readonly Tool GitTool = new("MinGit","MinGit-2.56.1.2-64-bit.zip","cmd/git.exe",
        "https://github.com/git-for-windows/git/releases/download/v2.56.1.windows.2/MinGit-2.56.1.2-64-bit.zip",52686313,
        "e9a9cad9be796c049d2bf709aadb728d85615011675b8e0c67548bda66f30d28");
    internal static readonly Tool BepRuntime = new("BepInEx 793","bepinex-793-win64.zip","winhttp.dll",
        "https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip",34339235,
        "5b63d7d0e92a2448ccd13b738ff95ff1cc1026c6d718555d4df8e6c824953ac4");

    internal static string? SystemGit()
    {
        var exe = Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Git","cmd","git.exe");
        return File.Exists(exe) ? exe : null;
    }

    // Stop at stage boundaries: do not interrupt shared compiler caches.
    internal static async Task<(int Code, string Output, string Error)> RunCompilerTool(ProcessStartInfo start)
    {
        using var p = Process.Start(start) ?? throw new HubError("无法启动构建工具。");
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, await output, await error);
    }

    internal string CachedTool(Tool tool) => Disk.Child(Combine(root,"downloads"),tool.File);
    internal bool VerifiedTool(Tool tool, Work work)
    {
        var path = CachedTool(tool);
        Disk.NoLinks(path);
        return File.Exists(path) && new FileInfo(path).Length == tool.Bytes &&
            Disk.Transfer(path, null, tool.Name, work, "校验缓存").Sha256 == tool.Sha256;
    }
}

public sealed partial class Vault
{
    private async Task<string> ToolExe(Tool tool, string stage, Work work)
    {
        var zip = new BuildTools(Root).CachedTool(tool);
        Disk.NoLinks(zip);
        if (!File.Exists(zip) || Disk.Sha(zip) != tool.Sha256)
        {
            var tmp = Combine(stage, tool.File);
            var urls = GitHubSource.DownloadUrls(State.Preferences.UpdateMirror, tool.Url).ToArray();
            Exception? last = null;
            foreach (var url in urls)
            {
                try
                {
                    await Fetch(url, tmp, new(tool.Name,"",tool.File,tool.Bytes,tool.Sha256),work,"下载构建工具");
                    Require(Disk.Sha(tmp)==tool.Sha256,tool.Name+" 下载校验失败。");
                    last = null;
                    break;
                }
                catch (Exception e) when (!work.Token.IsCancellationRequested &&
                    e is IOException or HttpRequestException or TaskCanceledException or HubError)
                {
                    last = e;
                    if (e is HubError && File.Exists(tmp)) File.Delete(tmp);
                }
            }
            if (last != null) throw last;
            File.Move(tmp,zip,true);
        }
        var folder = Combine(stage,tool.Name);
        work.Report("准备私有构建工具 · "+tool.Name);
        using var hold = File.OpenRead(zip);
        Require(Disk.Sha(zip)==tool.Sha256,"构建工具校验未通过。");
        Archives.Unpack(zip,folder,work,maxEntries:30000);
        var exe = Disk.Child(folder,tool.Entry);
        Require(File.Exists(exe),"构建工具文件不完整。");
        return exe;
    }
}
