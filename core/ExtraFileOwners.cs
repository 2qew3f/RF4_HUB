using System.Runtime.InteropServices;

namespace Rf4Hub;

// Ask Windows about the actual file owners only after a move has failed.
// No forced shutdown, service termination or automatic response to a save dialog.
internal static class ExtraFileOwners
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Owner
    {
        public int Pid;
        public System.Runtime.InteropServices.ComTypes.FILETIME Start;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct App
    {
        public Owner Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Service;
        public int Type, Status, Session, Restartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint session, uint flags, string key);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint session, uint count, string[] files,
        uint apps, IntPtr processes, uint services, IntPtr names);
    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint session, out uint needed, ref uint count,
        [In, Out] App[] apps, ref uint reasons);
    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint session);

    internal static bool RequestExit(string path, Work work)
    {
        if (RmStartSession(out var session, 0, NewId()) != 0) return false;
        try
        {
            IEnumerable<string> files = Directory.Exists(path) ? Disk.Files(path) : [path];
            foreach (var batch in files.Chunk(512))
            {
                work.Token.ThrowIfCancellationRequested();
                if (RmRegisterResources(session, (uint)batch.Length, batch, 0, IntPtr.Zero, 0, IntPtr.Zero) != 0)
                    return false;
            }
            var owners = new App[64];
            uint count = (uint)owners.Length, reasons = 0;
            if (RmGetList(session, out _, ref count, owners, ref reasons) != 0) return false;
            using var current = System.Diagnostics.Process.GetCurrentProcess();
            bool requested = false;
            foreach (var owner in owners.Take((int)count))
            {
                // RmMainWindow / RmOtherWindow in this interactive session only.
                if (owner.Type is not (1 or 2) || owner.Session != current.SessionId ||
                    owner.Process.Pid == Environment.ProcessId) continue;
                var time = owner.Process.Start;
                Vault.RequestExtraExit(owner.Process.Pid,
                    DateTime.FromFileTimeUtc(((long)time.dwHighDateTime << 32) | (uint)time.dwLowDateTime), null, work);
                requested = true;
            }
            return requested;
        }
        finally { RmEndSession(session); }
    }
}
