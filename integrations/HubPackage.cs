using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Rf4Hub;

public sealed class HubPackage
{
    internal const long MaxZip = 256L << 20;
    public static string Name(string version) => $"RF4-Hub-Desktop-v{version}-win-x64.zip";
    public string Version { get; }
    public string Folder { get; }
    public string Root { get; }
    public string PublishedSha { get; internal set; } = "";
    public string VerifiedDigest { get; private set; } = "";
    public string Manifest => Combine(Folder,"files.json");
    internal string Zip => Combine(Folder,"download.zip");
    public string Worker => Combine(Folder,"worker.exe");
    public string App => Combine(Root,"RF4Hub.exe");
    private HubPackage(string folder,string version)
    {
        Folder = Disk.Canonical(folder);
        Root = GetDirectoryName(Folder)!;
        Version = version;
        Require(Regex.IsMatch(GetFileName(Folder),@"\A\.rf4-update-[a-f0-9]{32}\z"),"更新目录不正确。");
        Disk.NoLinks(Folder);
    }
    internal static HubPackage Create(string root,string version)
    {
        var stage = new HubPackage(Combine(root,".rf4-update-"+NewId()),version);
        Directory.CreateDirectory(stage.Folder);
        return stage;
    }
    internal static bool Allowed(string path) => Regex.IsMatch(path,
        @"\A(?:LICENSE|RF4Hub\.exe|WebView2Loader\.dll|README\.md|web/[a-z0-9/_-]+\.(?:svg|webp|js|html|css)|catalog/[a-z0-9/_.-]+\.json|catalog/themes/[a-z0-9-]+\.rf4theme|docs/(?:unified-entry|migration-from-ofcl)\.md|notices/[\w.-]+\.(?:txt|md)|compatibility/(?:bin/(?:launcher|join|join-config-key)\.exe|docs/(?:README|join-exe|release|packaging|architecture|upgrade)\.md|README\.md|LICENSE|rf4hub-compatibility\.json|快速开始\.txt|发布说明\.md))\z");

    // The old updater verifies the entire executable and probes it before committing.
    // Keep embedded helpers out of both the user library and the old update journal.
    public static void OpenEmbedded(Stream stream)
    {
        var id = Convert.ToHexStringLower(SHA256.HashData(stream));
        stream.Position = 0;
        var root = Combine(AppContext.BaseDirectory, ".rf4-components", id);
        Disk.NoLinks(root);
        using var archive = new ZipArchive(stream,ZipArchiveMode.Read);
        var names = new HashSet<string>(CI);
        long size = 0;
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            Require((name.StartsWith("compatibility/",StringComparison.Ordinal) || name.StartsWith("docs/",StringComparison.Ordinal))
                && Allowed(name) && names.Add(name) && entry.Length is >0 && entry.Length <= (192L<<20)-size &&
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint)==0 &&
                ((entry.ExternalAttributes>>16)&0xf000)!=0xa000, "内置组件清单不正确。");
            size += entry.Length;
        }
        Require(new[]{"launcher","join","join-config-key"}.All(x=>names.Contains($"compatibility/bin/{x}.exe")),
            "内置组件不完整。");
        var temp = root+"-"+NewId();
        bool install = !Directory.Exists(root);
        try
        {
            if (install) Disk.Space(AppContext.BaseDirectory,size);
            foreach (var entry in archive.Entries)
            {
                var path = Disk.Child(install?temp:root,entry.FullName);
                Disk.NoLinks(path);
                if (install)
                {
                    Directory.CreateDirectory(GetDirectoryName(path)!);
                    entry.ExtractToFile(path);
                }
                using var original = entry.Open();
                Require(new FileInfo(path).Length == entry.Length &&
                    Disk.Sha(path)==Convert.ToHexStringLower(SHA256.HashData(original)), "内置组件校验失败，请重新安装 Hub。");
            }
            if (install) Directory.Move(temp,root);
            UnifiedEntry.ComponentRoot = root;
        }
        finally { if (Directory.Exists(temp)) Disk.Remove(GetDirectoryName(temp)!,temp); }
    }

    private string Item(string path, string? section=null)
    {
        Require(Allowed(path),"更新包包含不支持的文件。");
        var file = Disk.Child(section==null ? Root : Combine(Folder,section),path);
        Disk.NoLinks(file);
        return file;
    }

    internal void Unpack(string expected, Work work)
    {
        using var input = File.OpenRead(Zip);
        Require(Convert.ToHexStringLower(SHA256.HashData(input))==expected,"更新包校验失败。");
        input.Position=0;
        using var archive = new ZipArchive(input,ZipArchiveMode.Read);
        Require(archive.Entries.Count is >0 and <=2048,"更新包内容不完整。");
        long size=0;
        var names = new HashSet<string>(CI);
        var files = new List<FileRecord>();
        foreach (var e in archive.Entries)
        {
            const string prefix="RF4-Hub/";
            Require(e.FullName.StartsWith(prefix,StringComparison.Ordinal) &&
                (e.ExternalAttributes & (int)FileAttributes.ReparsePoint)==0 &&
                ((e.ExternalAttributes>>16)&0xf000)!=0xa000,"更新包包含不支持的文件。");
            var path = e.FullName[prefix.Length..];
            _ = Item(path);
            Require(names.Add(path) && e.Length>=0 && e.Length<=(512L<<20)-size,"更新包内容不完整。");
            size+=e.Length;
        }
        Require(new[]{"RF4Hub.exe","web/index.html","web/start.js","web/bridge.js","catalog/appearance.json",
            "compatibility/bin/launcher.exe","compatibility/bin/join.exe","compatibility/bin/join-config-key.exe"}.All(names.Contains),
            "更新包内容不完整。");
        Disk.Space(Folder,size);
        var buffer = new byte[131072];
        foreach (var e in archive.Entries)
        {
            var name=e.FullName["RF4-Hub/".Length..];
            var target=Item(name,"next");
            Directory.CreateDirectory(GetDirectoryName(target)!);
            using var data = e.Open();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var output = new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            long written=0;
            int count;
            while ((count=data.Read(buffer))>0)
            {
                work.Token.ThrowIfCancellationRequested();
                written+=count;
                Require(written<=e.Length,"更新包大小不匹配。");
                output.Write(buffer,0,count);
                hash.AppendData(buffer,0,count);
            }
            output.Flush(true);
            Require(written==e.Length,"更新包大小不匹配。");
            files.Add(new(name,written,Convert.ToHexStringLower(hash.GetHashAndReset())));
        }
        var exe = FileVersionInfo.GetVersionInfo(Item("RF4Hub.exe","next"));
        Require(exe.ProductName=="RF4 Hub" && exe.ProductVersion?.Split('+')[0]==Version,
            "更新包版本与程序不一致。");
        Disk.Write(Manifest,files);
        VerifiedDigest=Disk.Sha(Manifest);
    }

    public static HubPackage Open(string folder, string version) => new(folder,version);

    // Write the complete undo plan before changing the first destination. The journal
    // remains live through the new executable's startup probe and any interrupted undo.
    internal sealed record Entry(string Path, string Before, string After);
    private string Journal => Combine(Folder,"transaction.json");
    public bool Pending => File.Exists(Journal);
    public static HubPackage? Interrupted(string root)
    {
        HubPackage? pending = null;
        foreach (var dir in Directory.EnumerateDirectories(root,".rf4-update-*"))
        {
            if (!Regex.IsMatch(GetFileName(dir),@"\A\.rf4-update-[a-f0-9]{32}\z")) continue;
            var stage = new HubPackage(dir,"");
            if (!stage.Pending) continue;
            Require(pending==null,"发现多次未完成的更新，请保留更新目录并检查备份。");
            Disk.NoLinks(stage.Journal);
            pending=stage;
        }
        return pending;
    }

    internal List<Entry> BeginInstall(string digest)
    {
        Disk.NoLinks(Manifest);
        Require(!Pending && Disk.Sha(Manifest)==digest,"更新包校验失败。");
        var records = Disk.Read<List<FileRecord>>(Manifest,1<<20);
        var plan = new List<Entry>();
        var seen = new HashSet<string>(CI);
        foreach (var f in records.OrderBy(x=>x.Path=="RF4Hub.exe"))
        {
            var file=Item(f.Path);
            Require(seen.Add(f.Path) && Disk.Sha(Item(f.Path,"next"))==f.Sha256,"更新包校验失败。");
            string before=File.Exists(file) ? Disk.Sha(file) : "";
            if (before!=f.Sha256) plan.Add(new(f.Path,before,f.Sha256));
        }
        Disk.Write(Journal,plan);
        return plan;
    }

    internal void Replace(Entry e)
    {
        var target=Item(e.Path);
        var next=Item(e.Path,"next");
        Directory.CreateDirectory(GetDirectoryName(target)!);
        if (e.Before=="") File.Move(next,target);
        else
        {
            var backup=Item(e.Path,"old");
            Directory.CreateDirectory(GetDirectoryName(backup)!);
            Require(Disk.Sha(target)==e.Before,"程序文件已变化，更新已停止。");
            File.Replace(next,target,backup);
        }
    }

    private void Settle() => File.Move(Journal,Combine(Folder,"settled.json"));

    public void Recover()
    {
        Disk.NoLinks(Journal);
        var plan=Disk.Read<List<Entry>>(Journal,2<<20);
        var seen=new HashSet<string>(CI);
        foreach (var e in plan.AsEnumerable().Reverse())
        {
            var target=Item(e.Path);
            Require(seen.Add(e.Path) && e.After.Length==64 && e.Before.Length is 0 or 64,"更新记录无效。");
            var current=File.Exists(target) ? Disk.Sha(target) : "";
            if (current==e.Before) continue;
            Require(current==e.After || current=="","程序文件已变化，已保留备份。");
            if (e.Before=="")
            {
                Require(!File.Exists(Item(e.Path,"next")),"程序文件已变化，已保留备份。");
                File.Delete(target);
            }
            else
            {
                var backup=Item(e.Path,"old");
                Require(Disk.Sha(backup)==e.Before,"更新备份校验失败。");
                File.Move(backup,target,true);
            }
        }
        Settle();
    }

    public void Install(string digest, Func<bool> healthy)
    {
        var plan=BeginInstall(digest);
        try
        {
            foreach (var entry in plan) Replace(entry);
            Require(healthy(),"新版启动检查未通过。");
            Settle();
        }
        catch
        {
            Recover();
            throw;
        }
    }

    public void Discard()
    {
        if (Pending) return;
        try { Disk.Remove(Root,Folder); }
        catch (Exception ex) when (ex is HubError or IOException or UnauthorizedAccessException) { }
    }

    public void MarkDone() => File.WriteAllText(Combine(Folder,"completed"),"RF4 Hub update " + GetFileName(Folder));

    public static void Cleanup(string root)
    {
        try
        {
            foreach (var folder in Directory.EnumerateDirectories(root,".rf4-update-*"))
            {
                if (!Regex.IsMatch(GetFileName(folder),@"\A\.rf4-update-[a-f0-9]{32}\z")) continue;
                var stage = new HubPackage(folder,"");
                var marker = Combine(folder,"completed");
                Disk.NoLinks(marker);
                if (File.Exists(marker) && new FileInfo(marker).Length<100 &&
                    File.ReadAllText(marker)=="RF4 Hub update " + GetFileName(folder)) stage.Discard();
            }
        }
        catch (Exception ex) when (ex is HubError or IOException or UnauthorizedAccessException) { }
    }
}
