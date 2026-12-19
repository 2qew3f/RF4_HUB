using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Rf4Hub;

public sealed partial class Vault
{
    private async Task<string> ClientSources(Stage stage, BuildRevision revision, Work work)
    {
        work.RequireInternet();
        string git = SystemGit() ?? await ToolExe(GitTool, stage.Path, work);
        string folder = Combine(stage.Path, "ofcm");
        Directory.CreateDirectory(folder);
        async Task<string> Run(params string[] args)
        {
            var psi = new ProcessStartInfo(git)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi) ?? throw new HubError("无法启动构建工具。");
            var output = p.StandardOutput.ReadToEndAsync();
            var error = p.StandardError.ReadToEndAsync();
            using var stop = work.Token.Register(() => { try { p.Kill(true); } catch (InvalidOperationException) {} });
            await p.WaitForExitAsync();
            await error;
            work.Token.ThrowIfCancellationRequested();
            Require(p.ExitCode == 0, "无法获取客户端增强源码，请检查网络后重试。");
            return (await output).Trim();
        }
        work.Report("获取客户端增强源码", 0, 0, revision.Commit[..8]);
        await Run("init","-q");
        await Run("fetch","--depth=1","--no-tags","https://github.com/OpenFisherCommunity/OFCM.git", revision.Commit);
        await Run("-c","core.autocrlf=false","checkout","--detach","FETCH_HEAD");
        Require(await Run("rev-parse","HEAD") == revision.Commit, "上游版本与锁定记录不符。");
        ValidateSource(folder, revision);
        return folder;
    }

    private static readonly Tool BepRuntime = new("BepInEx 793","bepinex-793-win64.zip","winhttp.dll",
        "https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip",34339235,
        "5b63d7d0e92a2448ccd13b738ff95ff1cc1026c6d718555d4df8e6c824953ac4");

    private static bool InteropOnly(string source) => Directory.Exists(source) &&
        !File.Exists(Combine(source, "ofcm-package.json")) && !Directory.Exists(Combine(source, "BepInEx")) &&
        (CI.Equals(GetFileName(source),"interop") ||
         OfcmInventory.CompilerInterop.Any(name => File.Exists(Combine(source, name + ".dll"))));

    private async Task<string> Bootstrap(string source, Stage stage, Work work)
    {
        var runtime = GetDirectoryName(await ToolExe(BepRuntime, stage.Path, work))!;
        var target = Combine(runtime, "BepInEx/interop");
        foreach (var file in Directory.EnumerateFiles(source, "*.dll"))
        {
            var name = GetFileName(file);
            Disk.Transfer(file, Disk.Child(target, name), name, work, "准备本地组件");
        }
        return runtime;
    }

    private static string MissingClient(string? source) => string.IsNullOrWhiteSpace(source)
        ? "客户端增强需要匹配的本机运行组件。可在这里指定已有增强客户端或离线包。"
        : "所选客户端组件不完整或版本不匹配，请重新选择。";

    private static string InteropDirectory(string source) => InteropOnly(source) ? source :
        Combine(Archives.FindRoot(source, "BepInEx/core"), "BepInEx/interop");

    private static IEnumerable<string> RuntimeFilesFrom(string local, bool complete) => complete
        ? InteropBundle.Runtime.Select(name => Disk.Child(local, name))
        : Directory.EnumerateFiles(local, "*.dll");

    private static string LocalInteropDigest(string source, bool complete, Work work)
    {
        if (File.Exists(source)) return Disk.Transfer(source, null, GetFileName(source), work).Sha256;
        var local = InteropDirectory(source);
        Disk.NoLinks(local);
        return Disk.Digest(RuntimeFilesFrom(local, complete)
            .Select(file => Disk.Transfer(file, null, GetFileName(file), work, "校验缓存")));
    }

    internal InstallStep ReviewClient(string sha, string? selected, Work work) =>
        ReviewClient(Revision(sha), selected, work.LocalOnly());

    // Both entry points review the same immutable release, exact local input
    // and separate network budgets. A missing cache never expands consent.
    private InstallStep ReviewClient(BuildRevision revision, string? selected, Work work, string? game = null)
    {
        var release = revision.Release ?? throw new HubError("找不到发布组件。");
        var label = "客户端 · MOD 增强版 " + revision.Api;
        if (Built("framework", revision) is {} ready)
            return new(ClientIntent, label, "已就绪", Revision:revision, PackageId:ready.Id, Digest:ready.Digest);
        var manual = !string.IsNullOrWhiteSpace(selected);
        var cached = !manual && release.Interop is {} bundle && VerifiedAsset(bundle, work);
        var path = cached ? "" : ClientSource(selected, game, build:true, playerOnly:true,
            water:revision.Api == WaterApi, complete:release.Interop != null, published:release.Interop);
        var published = path.Length == 0;
        Require(!published || !manual && release.Interop != null, MissingClient(selected));
        var playerBytes = VerifiedAsset(release.Client, work) ? 0 : release.Client.Bytes;
        var interopBytes = published && !cached ? release.Interop!.Bytes : 0;
        Require(Listed(revision) || playerBytes + interopBytes == 0, "此预览版已下架，请选择可用版本。");
        var digest = published ? null : LocalInteropDigest(path, release.Interop != null, work);
        return new(ClientIntent, label, "安装发布包", playerBytes + interopBytes, path, Revision:revision,
            Client:new(playerBytes, interopBytes, published, digest));
    }

    internal async Task<Package> InstallClient(InstallStep step, Work work)
    {
        var revision = step.Revision ?? throw new HubError("请重新预览。");
        var current = Revision(revision.Commit);
        Require(current with { Date=revision.Date, Title=revision.Title } == revision && revision.Release != null,
            "增强版本信息已变更，请重新预览。");
        if (Built("framework", revision) is {} ready)
        {
            Require(step.PackageId == null || ready.Id == step.PackageId && ready.Digest == step.Digest, Contracts.Error);
            return ready;
        }
        var transfer = step.Client ?? throw new HubError("请重新预览。");
        if (step.Bytes > 0) work.RequireInternet();
        var complete = revision.Release.Interop != null;
        var source = transfer.PublishedInterop
            ? await ReleaseZip(revision, true, transfer.InteropBytes > 0 ? work : work.LocalOnly(), interop:true)
            : Disk.Input(step.Source);
        using var sourceLock = File.Exists(source) ? File.OpenRead(source) : null;
        if (!transfer.PublishedInterop)
            Require(LocalInteropDigest(source, complete, work) == transfer.LocalDigest, "本地材料已变化或不完整，请重新检查后确认联网。");
        else
            Require(sourceLock != null && Disk.Sha(source) == revision.Release.Interop!.Sha256, Contracts.Error);

        using var stage = new Stage(this);
        Disk.Space(Root, 768L << 20);
        if (sourceLock != null)
        {
            if (transfer.PublishedInterop || InteropBundle.IsArchive(source))
                source = InteropBundle.Extract(source, stage.Path, work, GameVersion, complete);
            else
            {
                var unpack = Combine(stage.Path, "local");
                Archives.Unpack(source, unpack, work);
                source = Archives.FindRoot(unpack, "BepInEx/core");
            }
        }
        var local = InteropDirectory(source);
        Disk.NoLinks(local);
        var zip = await ReleaseZip(revision, true, transfer.PlayerBytes > 0 ? work : work.LocalOnly());
        using var locked = File.OpenRead(zip);
        Require(locked.Length == revision.Release.Client.Bytes && Disk.Sha(zip) == revision.Release.Client.Sha256, Contracts.Error);
        var player = Combine(stage.Path, "player");
        Archives.Unpack(zip, player, work, 1L << 30);
        player = Archives.FindRoot(player, "ofcm-package.json");
        var target = Combine(player, "BepInEx/interop");
        Require(!Directory.Exists(target), "OFCM 互操作组件与清单声明不符。");
        var copied = new List<FileRecord>();
        foreach (var file in RuntimeFilesFrom(local, complete))
        {
            var name = GetFileName(file);
            copied.Add(Disk.Transfer(file, Disk.Child(target, name), name, work, "准备本地组件"));
        }
        if (sourceLock == null) Require(Disk.Digest(copied) == transfer.LocalDigest, Contracts.Error);
        OfcmInventory.CheckReferences(target, bare:true, playerOnly:true, water:revision.Api == WaterApi, complete:complete);
        return PrepareFramework(player, work, revision.Commit, null, revision);
    }

    public async Task<Package> BuildClient(string sha, string? source, Work work)
    {
        var revision = Revision(sha);
        if (Built("framework", revision) is {} cached) return cached;
        if (revision.Release != null) return await InstallClient(ReviewClient(revision, source, work.LocalOnly()), work);
        source = ClientSource(source, build:true, water:revision.Api == WaterApi);
        Require(source.Length > 0, MissingClient(source));
        using var stage = new Stage(this);
        Disk.Space(Root, 512L << 20);
        if (InteropBundle.IsArchive(source)) source = InteropBundle.Extract(source, stage.Path, work, GameVersion);
        if (InteropOnly(source)) source = await Bootstrap(source, stage, work);
        var folder = await ClientSources(stage, revision, work);
        return PrepareFramework(source, work, revision.Commit, folder);
    }

    // Compile only C# inputs. No MSBuild targets, generators or project scripts from the repository.
    private void CompileClient(string source, string runtime, Work work, bool water)
    {
        var output = Combine(runtime, "BepInEx/plugins/OFCM");
        Directory.CreateDirectory(output);
        var refs = new List<MetadataReference>();
        void Reference(string path)
        {
            Disk.NoLinks(path);
            Require(File.Exists(path), "缺少客户端构建依赖：" + GetFileName(path));
            refs.Add(MetadataReference.CreateFromImage(File.ReadAllBytes(path)));
        }
        foreach (string dll in Directory.EnumerateFiles(Combine(runtime, "dotnet"), "*.dll"))
        {
            var name = GetFileName(dll);
            if (name.StartsWith("System.") && !name.Contains(".Native") || name is "netstandard.dll" or "mscorlib.dll" or "Microsoft.CSharp.dll")
                Reference(dll);
        }
        var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols:
            ["NET","NET6_0","NETCOREAPP","NET6_0_OR_GREATER","NET5_0_OR_GREATER","TRACE"]);
        foreach (var part in new[] { "Api", "Core", "BepInEx" })
        {
            work.Token.ThrowIfCancellationRequested();
            var name = "Rf4.Ofcm." + part;
            work.Report("编译客户端增强组件", 0, 0, name);
            if (part == "BepInEx")
            {
                foreach (var lib in OfcmInventory.CompilerCore)
                    Reference(Combine(runtime, "BepInEx/core", lib + ".dll"));
                foreach (var lib in water ? OfcmInventory.WaterInterop : OfcmInventory.CompilerInterop)
                    Reference(Combine(runtime, "BepInEx/interop", lib + ".dll"));
            }
            var root = Combine(source, "client/src", name);
            var trees = Disk.Files(root).Where(x => x.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x, StringComparer.Ordinal).Select(x => CSharpSyntaxTree.ParseText(File.ReadAllText(x),
                    options, Disk.Rel(root, x), cancellationToken: work.Token)).ToList();
            if (water && part == "BepInEx")
                foreach (var file in new[] { "WaterLanding.cs", "WaterFixtures.cs" })
                {
                    var shared = Combine(source, "sdk/unity/Shared", file);
                    Disk.NoLinks(shared);
                    trees.Add(CSharpSyntaxTree.ParseText(File.ReadAllText(shared), options, file, cancellationToken: work.Token));
                }
            trees.Add(CSharpSyntaxTree.ParseText("""
                global using System; global using System.IO; global using System.Collections.Generic;
                global using System.Linq; global using System.Net.Http; global using System.Threading;
                global using System.Threading.Tasks;
                [assembly:System.Reflection.AssemblyVersion("1.0.0.0")]
                [assembly:System.Runtime.Versioning.TargetFramework(".NETCoreApp,Version=v6.0")]
                """, options));
            var build = CSharpCompilation.Create(name, trees, refs, new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                nullableContextOptions: NullableContextOptions.Enable, deterministic: true));
            var target = Combine(output, name + ".dll");
            using (var dest = File.Create(target))
            {
                var result = build.Emit(dest, cancellationToken:work.Token);
                if (!result.Success)
                {
                    var errors = result.Diagnostics.Where(x => x.Severity == DiagnosticSeverity.Error).Take(48);
                    File.WriteAllLines(Combine(Root, "reports/build-client.log"), errors.Select(x => x.ToString()));
                    throw new HubError("客户端编译失败，请查看 reports/build-client.log。");
                }
            }
            Reference(target);
        }
    }
}
