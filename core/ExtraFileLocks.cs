using System.Diagnostics;
using System.ComponentModel;

namespace Rf4Hub;

public sealed partial class Vault
{
    private static bool MoveAccessDenied(Exception e) =>
        e is UnauthorizedAccessException || e is IOException && (e.HResult & 0xffff) == 5;

    private static bool MoveSharingViolation(Exception e) => e is IOException && (e.HResult & 0xffff) is 32 or 33;

    // Retry temporary sharing violations. Never replace a target or discard unsaved data.
    private static void MoveExtra(string from, string to, Work work, bool closeOwners)
    {
        for (int attempt = 0; ; attempt++)
        {
            work.Token.ThrowIfCancellationRequested();
            Disk.NoLinks(from);
            Disk.NoLinks(to);
            try { MoveItem(from, to); return; }
            catch (Exception e) when (MoveSharingViolation(e) || MoveAccessDenied(e))
            {
                if (attempt == 2 && closeOwners && OperatingSystem.IsWindows() &&
                    Environment.GetCommandLineArgs() is not [_, "--backup-extras", ..])
                {
                    if (!ExtraFileOwners.RequestExit(from, work) && MoveAccessDenied(e)) throw;
                }
                if (attempt >= 5)
                {
                    if (MoveSharingViolation(e) && closeOwners) throw new HubError("文件仍被占用，请完成保存或退出确认后重试。\n" + from);
                    throw;
                }
                work.Token.WaitHandle.WaitOne(150 * (attempt + 1));
            }
        }
    }

    private static void CloseExtraGame(string root, Work work)
    {
        var game = Combine(root, "rf4_x64.exe");
        foreach (var p in Processes().Where(p => p.Name == "rf4_x64" && CI.Equals(p.Path, game)).ToArray())
            RequestExtraExit(p.Id, p.Started, game, work);
    }

    internal static void RequestExtraExit(int id, DateTime? started, string? expectedPath, Work work)
    {
        work.Token.ThrowIfCancellationRequested();
        try
        {
            using var process = Process.GetProcessById(id);
            if (process.HasExited || started == null || process.StartTime.ToUniversalTime() != started) return;
            if (expectedPath != null && !CI.Equals(process.MainModule?.FileName, expectedPath)) return;
            var name = process.ProcessName;
            work.Report("正在等待程序保存并退出", item: name);
            Require(process.CloseMainWindow() || process.HasExited, name + " 正在占用文件，无法自动关闭。请保存并退出后重试。");
            for (int i = 0; i < 120; i++)
            {
                if (process.WaitForExit(250)) return;
                work.Token.ThrowIfCancellationRequested();
            }
            throw new HubError(name + " 尚未退出，请在该程序中完成保存或退出确认后重试。");
        }
        catch (ArgumentException) { /* exited before lookup */ }
        catch (InvalidOperationException) when (!ProcessExists(id)) { }
        catch (Win32Exception) { throw new HubError("无法请求占用程序正常退出，请先保存并关闭它。"); }
    }

    private static bool ProcessExists(int id)
    {
        try { using var p = Process.GetProcessById(id); return !p.HasExited; }
        catch (ArgumentException) { return false; }
    }
}
