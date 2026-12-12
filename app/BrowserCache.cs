using System.Diagnostics;

namespace Rf4Hub;

// A WebView2 process may retain its profile for several seconds after the last
// controller is disposed. Give an immediate reopen a free profile instead of
// blocking on the old renderer. Share the small pool across libraries: all
// durable settings and state live in the vault, never in browser storage.
internal sealed class BrowserCache(string directory, FileStream lease) : IDisposable
{
    internal string Folder => directory;

    public void SetOwner(uint pid)
    {
        lease.Position = 0;
        lease.SetLength(0);
        lease.Write(BitConverter.GetBytes(pid));
        lease.Flush();
    }

    private static bool Draining(FileStream stream)
    {
        if (stream.Length != 4)
            return false;
        Span<byte> data = stackalloc byte[4];
        stream.ReadExactly(data);
        try
        {
            using var process = Process.GetProcessById(BitConverter.ToInt32(data));
            return !process.HasExited && process.ProcessName.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    internal static BrowserCache Rent()
    {
        var root = Path.Combine(Program.Profile, "Views");
        Directory.CreateDirectory(root);
        for (int i = 0; i < 8; i++)
        {
            var path = Path.Combine(root, "view-" + i);
            FileStream stream;
            try
            {
                stream = new FileStream(path + ".lease", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) { continue; }
            if (i < 7 && Draining(stream))
            {
                stream.Dispose();
                continue;
            }
            return new(path, stream);
        }
        throw new HubError("本机已打开多个 Hub 窗口，请先关闭其中一个。");
    }
    public void Dispose() => lease.Dispose();
}
