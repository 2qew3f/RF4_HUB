using System.Diagnostics;
using System.Text.Json;
using Rf4Hub;
using static System.IO.Path;

internal static class StartupTimes
{
    internal static void Run(string exe, string root, bool ten = true)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var s in new[] { "--check-startup", "--workspace", root })
            info.ArgumentList.Add(s);
        List<int> times = [];
        for (int i = 0; i < 5; i++)
        {
            var now = DateTimeOffset.UtcNow;
            using var process = Process.Start(info)!;
            if (!process.WaitForExit(45000) || process.ExitCode != 0)
                throw new Exception("Startup check failed");
            var record = Disk.Read<JsonElement>(Combine(root, "reports", "startup.json"));
            if (ten && record.GetProperty("worlds").GetInt32() != 10)
                throw new Exception("Incomplete benchmark");
            Console.WriteLine(record.GetProperty("checkpoints").GetRawText().Replace("\n", "").Replace("\r", "") + " ready=" + record.GetProperty("milliseconds") + " exit=" + (int)(DateTimeOffset.UtcNow - now).TotalMilliseconds);
            times.Add((int)(record.GetProperty("at").GetDateTimeOffset() - now).TotalMilliseconds);
        }
        Console.WriteLine("Process launch to ready (ms): " + string.Join(", ", times));
        Console.WriteLine("Median ms: " + times.Order().ElementAt(2));
    }
}
