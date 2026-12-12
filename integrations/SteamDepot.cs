using Microsoft.Win32;
using System.Buffers.Binary;

namespace Rf4Hub;

// Offline support for unencrypted, local depot manifests. No Steam login, requests
// or downloads. Accept only a cache fingerprint shipped with this build of Hub.
internal static class SteamDepot
{
    public sealed record Entry(string Rel, long Size, string Sha1);
    public static string? Locate(ClientReference reference, string? custom)
    {
        var name = reference.DepotId + "_" + reference.DepotManifestId + ".manifest";
        if (!string.IsNullOrWhiteSpace(custom))
            return Disk.Input(custom);
        if (!OperatingSystem.IsWindows())
            return null;
        string? steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (string.IsNullOrWhiteSpace(steam))
            return null;
        var path = Combine(steam, "depotcache", name);
        return File.Exists(path) ? Disk.Input(path) : null;
    }

    private ref struct Reader(ReadOnlySpan<byte> bytes)
    {
        private ReadOnlySpan<byte> data = bytes;
        private ulong Varint()
        {
            ulong value = 0;
            for (var shift = 0; shift < 64 && !data.IsEmpty; shift += 7)
            {
                int b = data[0];
                data = data[1..];
                value |= (ulong)(b & 127) << shift;
                if (b < 128)
                    return value;
            }
            throw new HubError("Steam 清单数字格式错误。");
        }
        public bool Next(out int field, out ulong number, out ReadOnlySpan<byte> value)
        {
            field = 0;
            number = 0;
            value = default;
            if (data.IsEmpty)
                return false;
            var tag = Varint();
            field = checked((int)(tag >> 3));
            int length;
            switch (tag & 7)
            {
                case 0:
                    number = Varint();
                    return true;
                case 1:
                    length = 8;
                    break;
                case 2:
                    length = checked((int)Varint());
                    break;
                case 5:
                    length = 4;
                    break;
                default:
                    throw new HubError("不支持的 Steam 清单字段。");
            }
            Require(length <= data.Length, "Steam 清单不完整。");
            value = data[..length];
            data = data[length..];
            return true;
        }
    }

    public static List<Entry> Read(string path, DepotLock proof)
    {
        var info = new FileInfo(path);
        Require(info.Length is > 8 and < (32 << 20), "Steam 下载记录大小异常。");
        var bytes = File.ReadAllBytes(path);
        Require(Convert.ToHexStringLower(SHA256.HashData(bytes)) == proof.CacheSha256, "本地 Steam 清单不匹配此构建。");
        Require(BinaryPrimitives.ReadUInt32LittleEndian(bytes) == 0x71f617d0, "Steam 清单格式不匹配。");
        var count = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4));
        var payload = new Reader(bytes.AsSpan(8, count));
        var seen = new HashSet<string>(CI);
        var files = new List<Entry>();
        while (payload.Next(out var tag, out _, out var raw))
        {
            if (tag != 1)
                continue;
            var item = new Reader(raw);
            string? rel = null, hash = null;
            long size = 0;
            ulong flags = 0;
            while (item.Next(out var field, out var n, out var val))
            {
                if (field == 1)
                    rel = Encoding.UTF8.GetString(val).Replace('\\', '/');
                if (field == 2)
                    size = checked((long)n);
                if (field == 3)
                    flags = n;
                if (field == 5)
                    hash = Convert.ToHexStringLower(val);
            }
            if ((flags & 64) != 0)
                continue;
            Require(rel != null && seen.Add(rel) && hash?.Length == 40 && flags == 0, "Steam 记录中存在不支持的文件。");
            Disk.Child(GetDirectoryName(path)!, rel);
            files.Add(new(rel, size, hash));
        }
        Require(files.Count == proof.FileCount && files.Sum(x => x.Size) == proof.Bytes, "Steam 清单文件数或总大小不符。");
        return files;
    }
}
