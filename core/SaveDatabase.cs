using System.Runtime.InteropServices;
namespace Rf4Hub;

// Only open private staging copies. Windows ships SQLite; no installer or sqlite CLI is required.
internal sealed class SaveDatabase : IDisposable
{
    private const string Lib = "winsqlite3.dll";
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int size, out IntPtr stmt, IntPtr tail);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_close_v2(IntPtr db);

    private IntPtr handle;
    public SaveDatabase(string path)
    {
        Disk.NoLinks(path);
        Require(File.Exists(path), "未找到存档主库。");
        try
        {
            Require(sqlite3_open_v2(path, out handle, 2, IntPtr.Zero) == 0, "打不开临时存档，请检查文件与磁盘空间。");
            Run("PRAGMA trusted_schema=OFF");
            Run("PRAGMA foreign_keys=ON");
            // Read committed WAL frames before attempting a mode switch.
            Run("SELECT count(*) FROM sqlite_master");
            Require(One("PRAGMA journal_mode=DELETE") == "delete", "无法合并存档日志，请停服后重试。");
        }
        catch { Dispose(); throw; }
    }
    public void Dispose()
    {
        if (handle != IntPtr.Zero) sqlite3_close_v2(handle);
        handle = IntPtr.Zero;
    }

    public List<string> Rows(string sql)
    {
        Require(sqlite3_prepare_v2(handle, sql, -1, out var stmt, IntPtr.Zero) == 0, "存档结构不兼容或日志不完整，请使用原版备份检查。");
        try
        {
            List<string> rows = [];
            int rc;
            while ((rc = sqlite3_step(stmt)) == 100)
                rows.Add(Marshal.PtrToStringUTF8(sqlite3_column_text(stmt, 0)) ?? "");
            Require(rc == 101, "存档读写或约束校验失败，已停止处理。");
            return rows;
        }
        finally { sqlite3_finalize(stmt); }
    }
    public void Run(string sql) => Rows(sql);
    public string One(string sql) => Rows(sql).FirstOrDefault() ?? "";
    public int Count(string table) => int.Parse(One("SELECT count(*) FROM " + table));
    public HashSet<string> Tables() => Rows("SELECT name FROM sqlite_master WHERE type='table'").ToHashSet();
    public void Validate()
    {
        Require(One("PRAGMA integrity_check") == "ok", "SQLite 完整性检查未通过。");
        Require(Rows("PRAGMA foreign_key_check").Count == 0,
            "存档存在缺失的关联记录，无法安全迁移。");
    }
}
