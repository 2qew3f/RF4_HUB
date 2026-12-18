using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Rf4.Ofcm.LocalPortrait;

// Shared by the desktop picker and the managed mod. Only a content digest
// crosses the manifest boundary. Never accept a path supplied by a mod.
internal static class PortraitFile
{
    internal const int Size = 256;
    internal const int MaxBytes = 512 * 1024;
    internal static string Folder => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "RF4Hub", "Portraits");

    internal static string Digest(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    internal static bool ValidKey(string? key) => key is { Length: 64 }
        && key.All(c => c is >= 'a' and <= 'f' or >= '0' and <= '9');

    internal static (int Width, int Height) Dimensions(ReadOnlySpan<byte> data)
    {
        if (data.Length < 24 || !data[..16].SequenceEqual(new byte[] {
            137,80,78,71,13,10,26,10, 0,0,0,13, 73,72,68,82 }))
            throw new InvalidDataException("Invalid PNG header");
        return (BinaryPrimitives.ReadInt32BigEndian(data[16..]), BinaryPrimitives.ReadInt32BigEndian(data[20..]));
    }

    internal static byte[]? Read(string? key, string? directory = null)
    {
        if (!ValidKey(key)) return null;
        var path = Path.Combine(directory ?? Folder, key + ".png");
        if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
        using var file = File.OpenRead(path);
        if (file.Length is < 24 or > MaxBytes) return null;
        using var reader = new BinaryReader(file);
        var bytes = reader.ReadBytes((int)file.Length);
        return Digest(bytes) == key && Dimensions(bytes) == (Size, Size) ? bytes : null;
    }
}
