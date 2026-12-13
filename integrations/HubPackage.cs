using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Rf4Hub;

public sealed class HubPackage
{
    internal const long MaxZip = 256L << 20;
    public static string Name(string version) => $"RF4-Hub-v{version}-win-x64.zip";
    public string Version { get; }
    public string Folder { get; }
    public string Root { get; }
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
    private static bool Allowed(string path) => Regex.IsMatch(path,
        @"\A(?:LICENSE|RF4Hub\.exe|README\.md|web/[a-z0-9/_-]+\.(?:svg|webp|js|html|css)|catalog/[a-z0-9/_.-]+\.json|catalog/themes/[a-z0-9-]+\.rf4theme|notices/[\w.-]+\.(?:txt|md))\z");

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
        Require(new[]{"RF4Hub.exe","web/index.html","web/start.js","web/bridge.js","catalog/appearance.json"}.All(names.Contains),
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

    // The parent passes the digest directly, never a list of destination paths from the webview.
    public void Install(string digest, Func<bool> healthy)
    {
        Disk.NoLinks(Manifest);
        Require(Disk.Sha(Manifest)==digest,"更新包校验失败。");
        var records = Disk.Read<List<FileRecord>>(Manifest,1<<20);
        var applied = new Stack<(string Name,bool Existed)>();
        foreach (var f in records)
        {
            _ = Item(f.Path);
            Require(Disk.Sha(Item(f.Path,"next"))==f.Sha256,"更新包校验失败。");
        }
        try
        {
            foreach (var f in records.OrderBy(x=>x.Path=="RF4Hub.exe"))
            {
                var target=Item(f.Path);
                var source=Item(f.Path,"next");
                var backup=Item(f.Path,"old");
                bool existed=File.Exists(target);
                Directory.CreateDirectory(GetDirectoryName(target)!);
                if (existed)
                {
                    Directory.CreateDirectory(GetDirectoryName(backup)!);
                    File.Replace(source,target,backup);
                }
                else File.Move(source,target);
                applied.Push((f.Path,existed));
            }
            Require(healthy(),"新版启动检查未通过。");
        }
        catch
        {
            List<Exception> errors = [];
            foreach (var (name,existed) in applied)
            {
                try
                {
                    if (existed) File.Move(Item(name,"old"),Item(name),true);
                    else File.Delete(Item(name));
                }
                catch (Exception ex) { errors.Add(ex); }
            }
            if (errors.Count!=0) throw new AggregateException("更新回滚未完成。",errors);
            throw;
        }
    }

    public void Discard()
    {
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
