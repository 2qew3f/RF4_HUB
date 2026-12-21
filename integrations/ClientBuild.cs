using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static Rf4Hub.BuildTools;

namespace Rf4Hub;

public sealed partial class Vault
{
    internal InstallStep ReviewClient(string sha, string? selected, Work work) =>
        Runtimes.Review(BuildIndex, Revision(sha), selected, work.LocalOnly(), Assets);

    internal async Task<Package> InstallClient(InstallStep step, Work work)
    {
        var revision = step.Revision ?? throw new HubError("请重新预览。");
        BuildIndex.CheckLock(revision);
        Require(revision.Release != null, "增强版本信息已变更，请重新预览。");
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
            Require(ClientRuntimeSources.LocalInteropDigest(source, complete, work) == transfer.LocalDigest, "本地材料已变化或不完整，请重新检查后确认联网。");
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
        var local = ClientRuntimeSources.InteropDirectory(source);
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
        foreach (var file in ClientRuntimeSources.RuntimeFilesFrom(local, complete))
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
        if (revision.Release != null)
            return await InstallClient(Runtimes.Review(BuildIndex, revision, source, work.LocalOnly(), Assets), work);
        source = Runtimes.Select(source, build:true, water:revision.Api == WaterApi);
        Require(source.Length > 0, ClientRuntimeSources.MissingClient(source));
        using var stage = new Stage(this);
        Disk.Space(Root, 512L << 20);
        var build = new ClientSourceBuild(stage.Path, ToolExe);
        var (runtime, folder) = await build.Prepare(source, revision, work);
        return PrepareFramework(runtime, work, revision.Commit, folder);
    }
}

internal sealed class ClientSourceBuild(string stage, Func<Tool, string, Work, Task<string>> toolExe)
{
    internal async Task<(string Runtime, string Sources)> Prepare(string source, BuildRevision revision, Work work)
    {
        if (InteropBundle.IsArchive(source)) source = InteropBundle.Extract(source, stage, work, Vault.GameVersion);
        if (ClientRuntimeSources.InteropOnly(source)) source = await Bootstrap(source, work);
        return (source, await ClientSources(revision, work));
    }

    private async Task<string> ClientSources(BuildRevision revision, Work work)
    {
        work.RequireInternet();
        string git = SystemGit() ?? await toolExe(GitTool, stage, work);
        string folder = Combine(stage, "ofcm");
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
        Vault.ValidateSource(folder, revision);
        return folder;
    }

    private async Task<string> Bootstrap(string source, Work work)
    {
        var runtime = GetDirectoryName(await toolExe(BepRuntime, stage, work))!;
        var target = Combine(runtime, "BepInEx/interop");
        foreach (var file in Directory.EnumerateFiles(source, "*.dll"))
        {
            var name = GetFileName(file);
            Disk.Transfer(file, Disk.Child(target, name), name, work, "准备本地组件");
        }
        return runtime;
    }

    // Compile only C# inputs. No MSBuild targets, generators or project scripts from the repository.
    internal static void Compile(string source, string runtime, Work work, bool water, string log)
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
                    File.WriteAllLines(log, errors.Select(x => x.ToString()));
                    throw new HubError("客户端编译失败，请查看 reports/build-client.log。");
                }
            }
            Reference(target);
        }
    }
}
