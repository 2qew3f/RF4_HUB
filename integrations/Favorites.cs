using System.Runtime.InteropServices;

namespace Rf4Hub;

// Encrypt routing information and credentials together. Neither library.json nor
// exported saves, themes or diagnostic reports contain login profiles.
internal static class FavoriteVault
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Size; public IntPtr Data; }

    [DllImport("crypt32.dll")]
    private static extern bool CryptProtectData(ref Blob input, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll")]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr p);

    private static byte[] Transform(byte[] data, bool encrypt)
    {
        Require(OperatingSystem.IsWindows() && data.Length > 0, "保存登录信息需要 Windows 用户保护。");
        var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var input = new Blob { Size = data.Length, Data = handle.AddrOfPinnedObject() };
            Blob output;
            var nil = IntPtr.Zero;
            bool ok = encrypt
                ? CryptProtectData(ref input, nil, nil, nil, nil, 1, out output)
                : CryptUnprotectData(ref input, nil, nil, nil, nil, 1, out output);
            Require(ok, "当前 Windows 用户无法读写登录收藏，请检查用户权限或重置收藏。");
            try
            {
                var bytes = new byte[output.Size];
                Marshal.Copy(output.Data, bytes, 0, bytes.Length);
                return bytes;
            }
            finally
            {
                if (!encrypt) Marshal.Copy(new byte[output.Size], 0, output.Data, output.Size);
                LocalFree(output.Data);
            }
        }
        finally { handle.Free(); }
    }

    internal static List<SavedLogin> Read(string path)
    {
        Disk.NoLinks(path);
        if (!File.Exists(path)) return [];
        byte[] plain = Transform(Disk.Read<byte[]>(path, 2 << 20), false);
        try
        {
            return JsonSerializer.Deserialize<List<SavedLogin>>(plain, Disk.Json)
                ?? throw new HubError("无法读取登录收藏，请重置收藏。");
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    internal static void Write(string path, List<SavedLogin> entries)
    {
        Disk.NoLinks(path);
        if (entries.Count == 0) { File.Delete(path); return; }
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(entries, Disk.Json);
        try { Disk.Write(path, Transform(plain, true)); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}

internal sealed class SavedLogin
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string World { get; init; }
    public required string Server { get; init; }
    public required string Key { get; init; }
    public required string Account { get; init; }
    public required string Password { get; init; }
}
