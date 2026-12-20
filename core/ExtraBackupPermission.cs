namespace Rf4Hub;

public sealed partial class Vault
{
    // The elevated entry point accepts no destination, file names, commands or library paths.
    internal static string ExtraMask(ExtraBackupPlan plan) =>
        new(MovableExtras.Select(rel => plan.Items.Contains(rel) ? '1' : '0').ToArray());

    internal static void RunExtraBackup(string directory, string token, string mask)
    {
        var root = Disk.Input(directory);
        Require(Guid.TryParseExact(token, "N", out _) && mask.Length == MovableExtras.Length &&
            mask.All(c => c is '1' or '0') && mask.Contains('1') && root != GetPathRoot(root),
            "无效的备份请求。");
        foreach (var marker in new[] { "rf4_x64.exe", "package.conf" })
        {
            var path = Disk.Child(root, marker);
            Disk.NoLinks(path);
            Require(File.Exists(path), "游戏目录已变化。");
        }
        var items = MovableExtras.Where((_, i) => mask[i] == '1').ToArray();
        Require(items.SequenceEqual(MovableExtras.Where(rel => Path.Exists(Disk.Child(root, rel)))),
            "附加项已变化，请重新检查。");
        EnsurePathIdle(root);
        var plan = new ExtraBackupPlan(token, Disk.Child(root, "_official_backup/Hub-Extras-" + token), items);
        Disk.NoLinks(plan.Destination);
        Require(!Path.Exists(plan.Destination), "备份目录已存在，请重新检查目录。");
        MoveExtraFiles(root, plan, plan.Destination, new Work(), null);
    }

    private static bool Denied(Exception e) =>
        e is UnauthorizedAccessException || e is IOException && (e.HResult & 0xffff) == 5;

}
