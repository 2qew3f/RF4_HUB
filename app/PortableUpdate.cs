using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using static Rf4Hub.Guard;
namespace Rf4Hub;

internal static class PortableUpdate
{
    private static string Key(string root) => @"Local\RF4Hub-update-" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Disk.Canonical(root).ToUpperInvariant())));

    internal static bool Active(string root)
    {
        if (!EventWaitHandle.TryOpenExisting(Key(root),out var active)) return false;
        using (active) return true;
    }

    private static bool Check(HubPackage stage)
    {
        var sandbox = Path.Combine(stage.Folder,"probe");
        var info = new ProcessStartInfo(stage.App)
        {
            UseShellExecute=false, WorkingDirectory=stage.Root, WindowStyle=ProcessWindowStyle.Hidden,
            ArgumentList={"--check-startup","--workspace",sandbox}
        };
        using var process = Process.Start(info)!;
        if (!process.WaitForExit(45000))
        {
            process.Kill(true);
            process.WaitForExit(5000);
            return false;
        }
        return process.ExitCode==0 && File.Exists(Path.Combine(sandbox,"reports","startup.json"));
    }

    internal static void Start(HubPackage stage,bool restart, bool safeTheme)
    {
        Require(CI.Equals(Environment.ProcessPath,stage.App),"请从完整解压的便携版更新。");
        var signal = @"Local\RF4Hub-ready-" + NewId();
        using var ready = new EventWaitHandle(false,EventResetMode.ManualReset,signal);
        File.Copy(stage.App,stage.Worker);
        var info = new ProcessStartInfo(stage.Worker)
        {
            UseShellExecute=false, WorkingDirectory=stage.Folder, CreateNoWindow=true,
            ArgumentList={"--finish-update",Environment.ProcessId.ToString(),stage.Version,
                stage.VerifiedDigest,signal,restart ? (safeTheme ? "safe" : "restart") : "exit"}
        };
        using var helper = Process.Start(info)!;
        for (int i=0;i<160;i++)
        {
            if (ready.WaitOne(50)) return;
            if (helper.HasExited) break;
        }
        throw new HubError("无法启动更新程序。");
    }

    internal static int Finish(string[] args)
    {
        if (args is not ["--finish-update",var pid,var version,var digest,var signal,var mode] ||
            !int.TryParse(pid,out var parentId) || mode is not ("restart" or "safe" or "exit")) return 2;
        var stage=HubPackage.Open(AppContext.BaseDirectory,version);
        bool success=false;
        using (var active=new EventWaitHandle(false,EventResetMode.ManualReset,Key(stage.Root),out var owned))
        {
            if (!owned) return 2;
            using var parent=Process.GetProcessById(parentId);
            if (!CI.Equals(parent.MainModule?.FileName,stage.App) || !CI.Equals(Environment.ProcessPath,stage.Worker) ||
                Disk.Sha(stage.App)!=Disk.Sha(stage.Worker)) return 2;
            using var ready=EventWaitHandle.OpenExisting(signal);
            ready.Set();
            if (!parent.WaitForExit(30000)) return 2;
            string result;
            try
            {
                stage.Install(digest,()=>Check(stage));
                success=true;
                result="installed";
            }
            catch (AggregateException)
            {
                MessageBox.Show("RF4 Hub · 更新还原未完成。请保留以下目录中的备份 / Keep the backup at:\n"+stage.Folder,
                    "RF4 Hub",MessageBoxButtons.OK,MessageBoxIcon.Error);
                return 3;
            }
            catch { result="rollback"; }
            try
            {
                var report=Path.Combine(stage.Root,"Config","last-update.json");
                Disk.NoLinks(report);
                Disk.Write(report,new { result, version=stage.Version });
                stage.MarkDone();
            }
            catch (Exception ex) when (ex is HubError or IOException or UnauthorizedAccessException) { }
        }
        if (mode!="exit")
        {
            var start = new ProcessStartInfo(stage.App) { UseShellExecute=false, WorkingDirectory=stage.Root };
            if (mode=="safe") start.ArgumentList.Add("--safe-theme");
            Process.Start(start)?.Dispose();
        }
        return success?0:1;
    }
}
