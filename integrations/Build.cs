using System.Diagnostics;
using static Rf4Hub.BuildTools;

namespace Rf4Hub;

public sealed partial class Vault
{
    public const string EnhancedSourceVersion = "v0.1.13";
    public const long BuildSpace = 3200L << 20;
    internal static string SimulatorPin => Fallback.Simulator;
    internal static string FrameworkPin => Fallback.Commit;
    internal static string EnhancedBuild => EnhancedSourceVersion + "+" + SimulatorPin[..7];
    // Older RF4SS builds ignore unknown -X names. Keep its version and revision
    // independent of both the Hub build and the separately selected OFCM layer.
    internal static string ServerFlags(BuildRevision r)
    {
        Require(Supported(r), "内置增强版的源码版本信息无效。");
        const string set = " -X rf4server/internal/buildinfo.";
        return "-s -w" + set + "GitCommit=" + r.Simulator + set + "Version=" + r.Stock[1..] +
            set + "OverlayCommit=" + r.Commit + set + "OverlayAPI=" + r.Api;
    }

    public async Task<Package> BuildEnhanced(string sourceId, string? goExe, Work work, BuildRevision? revision = null)
    {
        var selected = revision == null ? Fallback : Revision(revision.Commit);
        var rel = State.Package(sourceId);
        Require(rel.Kind == "server" && BuildCatalog.ResourcesMatch(selected, rel.Version, rel.GameVersion, rel.Host),
            "找不到匹配的增强版本，请重新选择。");
        using var stage = new Stage(this);
        if (selected.Release?.Server != null)
            return await InstallPrebuilt(rel, selected, stage, work);
        work.RequireInternet();
        Disk.Space(Root, BuildSpace);
        var build = new ServerSourceBuild(stage.Path, Combine(Root, "reports", "build-ofcm.log"), ToolExe, RunCompilerTool,
            () => ReleaseZip(selected, false, work), target => PackagesForDeployment().Deploy(rel, target, work));
        var result = await build.Compile(selected, goExe, work);
        WriteBuildIdentity(result, selected);
        return RegisterPackage(stage, StagedPackage.CollectEnhanced(result, stage.Path, work, selected), work);
    }
}

// Only the caller owns the stage and can publish its result to the library.
internal sealed class ServerSourceBuild(string stage, string logs, Func<Tool, string, Work, Task<string>> toolExe,
    Func<ProcessStartInfo, Task<(int Code, string Output, string Error)>> execute,
    Func<Task<string>> releaseZip, Action<string> deployStock)
{
    internal async Task<string> Compile(BuildRevision selected, string? goExe, Work work)
    {
        string go = string.IsNullOrWhiteSpace(goExe) ? await toolExe(GoTool, stage, work) : Disk.Input(goExe);
        Require(CI.Equals(GetFileName(go), "go.exe"), "请选择 Go 1.27.3 工具链的 go.exe。");
        string git = SystemGit() ?? await toolExe(GitTool, stage, work);
        var sim = Combine(stage, "sim");
        var ofcm = Combine(stage, "ofcm");
        await File.WriteAllTextAsync(logs, "OFCM " + selected.Commit + Environment.NewLine, work.Token);
        async Task<string> Run(string where, string exe, string label, params string[] args)
        {
            work.Report(label);
            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                WorkingDirectory = where,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            foreach (var arg in args)
                start.ArgumentList.Add(arg);
            start.Environment["GIT_TERMINAL_PROMPT"] = "0";
            start.Environment["PATH"] = GetDirectoryName(git) + ";" + GetDirectoryName(go) + ";" + Environment.GetEnvironmentVariable("PATH");
            start.Environment.Remove("GOROOT");
            // The module hashes are pinned by upstream go.sum. Keep Go verification enabled.
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GOPROXY")) &&
                System.Globalization.CultureInfo.CurrentCulture.Name == "zh-CN")
                start.Environment["GOPROXY"] = "https://goproxy.cn|https://proxy.golang.org";
            start.Environment["GOPATH"] = Combine(stage,"gp");
            start.Environment["GOCACHE"] = Combine(stage,"gc");
            start.Environment["GOFLAGS"] = "-modcacherw";
            start.Environment["GOWORK"] = "off";
            start.Environment["GOTOOLCHAIN"] = "local";
            start.Environment["CGO_ENABLED"] = "0";
            var (code, text, error) = await execute(start);
            File.AppendAllText(logs, label + "\n" + text + error + Environment.NewLine);
            work.Token.ThrowIfCancellationRequested();
            Require(code == 0, label + "失败。请查看资料库 reports/build-ofcm.log。");
            return text.Trim();
        }
        async Task Fetch(string name, string commit, string folder)
        {
            Directory.CreateDirectory(folder);
            await Run(folder, git, "准备独立工作目录", "init", "-q");
            await Run(folder, git, "获取锁定版本 · " + name, "fetch", "--depth=1", "--no-tags",
                "https://github.com/OpenFisherCommunity/" + name + ".git", commit);
            await Run(folder, git, "检出 " + name, "-c", "core.autocrlf=false", "checkout", "--detach", "FETCH_HEAD");
            Require(await Run(folder, git, "校验提交", "rev-parse", "HEAD") == commit, "上游版本与锁定记录不符。");
        }
        Require((await Run(stage, go, "检查 Go 环境", "version")).Contains("go1.27.3 windows/amd64"),
            "此增强版需要 Windows x64 Go 1.27.3。");
        if (selected.Release!=null)
        {
            var zip = await releaseZip();
            Archives.Unpack(zip,ofcm,work,64L<<20);
            Require(!File.Exists(Combine(ofcm,"server/overlay/compatibility.json")), Contracts.Error);
            var locked=Vault.InspectLock(selected.Commit,selected.Date,selected.Title,
                Disk.Read<JsonElement>(Combine(ofcm,"server/overlay/upstream.lock.json"),65536),
                selected.Api);
            Require(locked==(selected with {Release=null}),"源码与预览版本不符，请重新检查。");
        }
        else
        {
            await Fetch("OFCM", selected.Commit, ofcm);
            Vault.ValidateSource(ofcm, selected);
        }
        await Fetch("rf4_server_simulator", selected.Simulator, sim);
        Vault.ValidateSourceHost(sim, selected);
        var overlay = Combine(ofcm, "server", "overlay");
        var patch = Combine(overlay, "patches", "core.patch");
        await Run(sim, git, "预检增强补丁", "apply", "--check", "--whitespace=nowarn", patch);
        await Run(sim, git, "应用增强补丁", "apply", "--whitespace=nowarn", patch);
        var files = Combine(overlay, "files");
        foreach (string file in Disk.Files(files))
        {
            var dest = Disk.Child(sim, Disk.Rel(files, file));
            Directory.CreateDirectory(GetDirectoryName(dest)!);
            File.Copy(file, dest);
        }
        await Run(sim, go, "验证服务端与 OFCM · 可能需要数分钟", "test", "-count=1", "./...");
        string result = Combine(stage, "result");
        deployStock(result);
        foreach (string name in new[] { "gateway", "gameserver", "seed", "admin" })
        {
            var cmd = name is "gateway" or "gameserver" ? "ofcm-" + name : name;
            await Run(sim, go, "编译 " + cmd, "build", "-trimpath", "-buildvcs=false", "-ldflags",
                Vault.ServerFlags(selected),
                "-o", Combine(result, "bin", name + ".exe"), "./cmd/" + cmd);
        }
        File.Delete(Combine(result, "rf4ss-core.json"));
        File.Delete(Combine(result, "rf4ss-compatibility.json"));
        return result;
    }
}
