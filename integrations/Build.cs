using System.Diagnostics;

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

    private async Task<Package> BuildPrebuiltEnhanced(Package stock, BuildRevision selected, Stage stage, Work work)
    {
        var zip = await ReleaseZip(selected, false, work);
        var extracted = Combine(stage.Path, "prebuilt");
        Archives.Unpack(zip, extracted, work, 512L << 20, 32);
        var root = Archives.FindRoot(extracted, "ofcm-compatibility.json");
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(x => GetRelativePath(root, x).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();
        Require(files.SequenceEqual(new[] {
            "LICENSE-OFCM", "LICENSE-RF4SS", "bin/admin.exe", "bin/gameserver.exe",
            "bin/gateway.exe", "bin/seed.exe", "ofcm-compatibility.json"
        }, StringComparer.Ordinal), "预编译服务端包含未授权文件。");
        var manifest = Disk.Read<JsonElement>(Combine(root, "ofcm-compatibility.json"), 65536);
        string Text(string name) => manifest.GetProperty(name).GetString() ?? "";
        Require(manifest.GetProperty("schema").GetInt32() == 1 &&
            manifest.GetProperty("component").GetString() == "ofcm" &&
            Text("apiVersion") == selected.Api && Text("gameVersion") == selected.Game &&
            Text("commit") == selected.Commit && Text("stock") == selected.Stock &&
            manifest.GetProperty("platform").GetString() == "win-x64", "预编译服务端身份与选择不符。");
        var upstream = manifest.GetProperty("upstream");
        Require(upstream.GetProperty("schema").GetInt32() == 1 &&
            upstream.GetProperty("component").GetString() == "rf4ss" &&
            upstream.GetProperty("hostApi").GetString() == Rf4ssHostApi &&
            upstream.GetProperty("gameVersion").GetString() == selected.Game &&
            upstream.GetProperty("commit").GetString() == selected.Simulator, "预编译服务端的 RF4SS 身份不符。");
        var required = manifest.GetProperty("capabilities").EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
        Require(required.Length > 0 && required.All(Rf4ssCapabilities.Contains) &&
            (selected.Compatibility == null || selected.Compatibility.Capabilities.Order(StringComparer.Ordinal).SequenceEqual(required.Order(StringComparer.Ordinal))), "预编译服务端能力清单不符。");
        var resources = upstream.GetProperty("resources");
        Require(resources.ValueKind == JsonValueKind.Object &&
            resources.TryGetProperty("server_data/static.sqlite3", out var staticHash) &&
            resources.TryGetProperty("server_data/compat_parts.json", out var partsHash) &&
            staticHash.GetString() is { Length: 64 } && partsHash.GetString() is { Length: 64 }, "预编译服务端缺少资源摘要。");
        var result = Combine(stage.Path, "result");
        DeployPackage(stock, result, work);
        var entries = manifest.GetProperty("files");
        Require(entries.ValueKind == JsonValueKind.Object && entries.EnumerateObject().Count() == 6,
            "预编译服务端文件清单不完整。");
        foreach (var resource in new[] { "server_data/static.sqlite3", "server_data/compat_parts.json" })
        {
            var expected = resources.GetProperty(resource).GetString();
            var actual = Disk.Transfer(Disk.Child(result, resource), null, resource, work, "核对服务端资源").Sha256;
            Require(actual == expected, "预编译服务端与服务资源不匹配。请重新选择服务端版本。");
        }
        foreach (var name in new[] { "gateway", "gameserver", "seed", "admin" })
        {
            var relative = "bin/" + name + ".exe";
            var source = Disk.Child(root, relative);
            var destination = Disk.Child(result, relative);
            Require(entries.TryGetProperty(relative, out var hash) && hash.GetString() == Disk.Transfer(source, null, relative, work, "核对预编译服务端").Sha256,
                "预编译服务端文件摘要不符。");
            Directory.CreateDirectory(GetDirectoryName(destination)!);
            File.Copy(source, destination, true);
        }
        foreach (var name in new[] { "LICENSE-OFCM", "LICENSE-RF4SS" })
        {
            var source = Disk.Child(root, name);
            Require(entries.TryGetProperty(name, out var hash) && hash.GetString() == Disk.Transfer(source, null, name, work, "核对许可证").Sha256,
                "预编译服务端许可证摘要不符。");
        }
        var package = Collect(result, stage, "enhanced", selected.ServerVersion, "OFCM 预编译增强版", stock.GameVersion,
            selected.Commit, work, serverApi: selected.Api);
        return package;
    }

    public async Task<Package> BuildEnhanced(string sourceId, string? goExe, Work work, BuildRevision? revision = null)
    {
        work.RequireInternet();
        var selected = revision == null ? Fallback : Revision(revision.Commit);
        var rel = State.Package(sourceId);
        Require(rel.Kind == "server" && rel.Version == selected.Stock && rel.GameVersion == selected.Game, $"请先安装社区标准版 {selected.Stock}。");
        using var stage = new Stage(this);
        Disk.Space(Root, BuildSpace);
        if (selected.Release?.Server != null)
            return await BuildPrebuiltEnhanced(rel, selected, stage, work);
        string go = string.IsNullOrWhiteSpace(goExe) ? await ToolExe(GoTool,stage.Path,work) : Disk.Input(goExe);
        Require(CI.Equals(GetFileName(go), "go.exe"), "请选择 Go 1.27.3 工具链的 go.exe。");
        string git = SystemGit() ?? await ToolExe(GitTool,stage.Path,work);
        var sim = Combine(stage.Path, "sim");
        var ofcm = Combine(stage.Path, "ofcm");
        var logs = Combine(Root, "reports", "build-ofcm.log");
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
            start.Environment["GOPATH"] = Combine(stage.Path,"gp");
            start.Environment["GOCACHE"] = Combine(stage.Path,"gc");
            start.Environment["GOFLAGS"] = "-modcacherw";
            start.Environment["GOWORK"] = "off";
            start.Environment["GOTOOLCHAIN"] = "local";
            start.Environment["CGO_ENABLED"] = "0";
            using var p = Process.Start(start) ?? throw new HubError("无法启动构建工具。");
            var output = p.StandardOutput.ReadToEndAsync();
            var error = p.StandardError.ReadToEndAsync();
            // Stop at stage boundaries: do not interrupt shared compiler caches.
            await p.WaitForExitAsync();
            var text = await output;
            File.AppendAllText(logs, label + "\n" + text + await error + Environment.NewLine);
            work.Token.ThrowIfCancellationRequested();
            Require(p.ExitCode == 0, label + "失败。请查看资料库 reports/build-ofcm.log。");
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
        Require((await Run(stage.Path, go, "检查 Go 环境", "version")).Contains("go1.27.3 windows/amd64"),
            "此增强版需要 Windows x64 Go 1.27.3。");
        if (selected.Release!=null)
        {
            var zip=await ReleaseZip(selected,false,work);
            Archives.Unpack(zip,ofcm,work,64L<<20);
            var locked=InspectLock(selected.Commit,selected.Date,selected.Title,
                Disk.Read<JsonElement>(Combine(ofcm,"server/overlay/upstream.lock.json"),65536),
                selected.Api);
            Require(locked==(selected with {Release=null}),"源码与预览版本不符，请重新检查。");
        }
        else
        {
            await Fetch("OFCM", selected.Commit, ofcm);
            ValidateSource(ofcm, selected);
        }
        await Fetch("rf4_server_simulator", selected.Simulator, sim);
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
        string result = Combine(stage.Path, "result");
        DeployPackage(rel, result, work);
        foreach (string name in new[] { "gateway", "gameserver", "seed", "admin" })
        {
            var cmd = name is "gateway" or "gameserver" ? "ofcm-" + name : name;
            await Run(sim, go, "编译 " + cmd, "build", "-trimpath", "-buildvcs=false", "-ldflags",
                ServerFlags(selected),
                "-o", Combine(result, "bin", name + ".exe"), "./cmd/" + cmd);
        }
        return Collect(result, stage, "enhanced", selected.ServerVersion, "OFCM 增强版", rel.GameVersion, selected.Commit, work, serverApi: selected.Api);
    }
}
