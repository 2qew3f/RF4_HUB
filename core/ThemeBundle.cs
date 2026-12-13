using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using static Rf4Hub.Guard;

namespace Rf4Hub;

public record FreeDesign(string Id, Dictionary<string,string>? Files, JsonElement Values, long ImportedAt = 0);

// No extraction or file system paths in theme preferences.
public static class ThemeBundle
{
    // Art is binary in the archive, base64 only on the JSON channel.
    private const int ArtBudget = 768 * 1024;
    private static bool Art(string path) => path.EndsWith(".webp", StringComparison.Ordinal);
    private const string Cover = "assets/cover.webp";
    private const int MaxImageBytes = 192 * 1024;
    private static byte[] DecodeImage(string encoded)
    {
        Require(encoded.Length <= MaxImageBytes / 3 * 4, "主题封面过大。");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(encoded); }
        catch (FormatException) { throw new HubError("主题封面格式无效。"); }
        ReadOnlySpan<byte> p = bytes;
        Require(bytes.Length >= 30 && p[..4].SequenceEqual("RIFF"u8) && p[8..15].SequenceEqual("WEBPVP8"u8)
            && BinaryPrimitives.ReadUInt32LittleEndian(p[4..]) == bytes.Length - 8 &&
            (p[15] == 'X' || (BinaryPrimitives.ReadUInt32LittleEndian(p[16..]) + 1L) / 2 * 2 == bytes.Length - 20),
            "主题封面格式无效。");
        int w, h;
        if (p[15] == ' ' && p[23..26].SequenceEqual(new byte[] { 157, 1, 42 }))
        {
            w = BinaryPrimitives.ReadUInt16LittleEndian(p[26..]) & 16383;
            h = BinaryPrimitives.ReadUInt16LittleEndian(p[28..]) & 16383;
        }
        else if (p[15] == 'L' && p[20] == 47)
        {
            var dimensions = BinaryPrimitives.ReadUInt32LittleEndian(p[21..]);
            w = (int)(dimensions & 16383) + 1;
            h = (int)((dimensions >> 14) & 16383) + 1;
        }
        else if (p[15] == 'X' && p.Length >= 58 && BinaryPrimitives.ReadUInt32LittleEndian(p[16..]) == 10 &&
                 BinaryPrimitives.ReadUInt32LittleEndian(p[20..]) == 16 && p[30..34].SequenceEqual("ALPH"u8))
        {
            // Single static alpha plane followed by a single lossy frame. No animation or metadata.
            var size = BinaryPrimitives.ReadUInt32LittleEndian(p[34..]);
            Require(size > 0 && size <= p.Length - 58, "主题封面格式无效。");
            var frame = p[(38 + (int)((size + 1) & ~1u))..];
            Require(frame.Length >= 18 && frame[..4].SequenceEqual("VP8 "u8) &&
                (BinaryPrimitives.ReadUInt32LittleEndian(frame[4..]) + 1L) / 2 * 2 == frame.Length - 8 &&
                frame[11..14].SequenceEqual(new byte[] { 157, 1, 42 }), "主题封面格式无效。");
            w = BinaryPrimitives.ReadUInt16LittleEndian(frame[14..]) & 16383;
            h = BinaryPrimitives.ReadUInt16LittleEndian(frame[16..]) & 16383;
            Require(w == 1 + (BinaryPrimitives.ReadUInt32LittleEndian(p[24..]) & 0xffffff) &&
                h == 1 + (BinaryPrimitives.ReadUInt32LittleEndian(p[26..]) >> 8), "主题封面格式无效。");
        }
        else throw new HubError("主题封面格式无效。");
        Require(w is > 0 and <= 2560 && h is > 0 and <= 1600, "主题封面过大。");
        return bytes;
    }
    private const int MaxFiles = 48;
    private const int MaxBytes = 512 * 1024;
    private static readonly Regex ApplicationFile = new(@"\A(?:index\.html|(?:vendor|theme)\.js|(?:base|theme)\.css)\z");
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly Regex Valid = new(@"\A(theme\.json|settings\.json|README\.md|assets/[a-z][a-z0-9-]{0,39}\.webp|styles/(?:theme|controls)\.css|assets/[a-z][a-z0-9-]{0,39}\.svg|(?:pages|dialogs)/[a-z][a-z0-9-]{0,39}\.html)\z");
    public static readonly Lazy<List<Dictionary<string,string>>> BuiltIn = new(() =>
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "catalog", "themes");
        List<Dictionary<string,string>> result = [];
        if (Directory.Exists(folder))
            foreach (var file in Directory.EnumerateFiles(folder, "*.rf4theme").Order().Take(16))
            {
                try { result.Add(Read(file)); }
                catch (Exception e) when (e is JsonException or IOException or InvalidDataException or ArgumentException or HubError or UnauthorizedAccessException)
                { /* Keep the stock UI available even when a bundled design is damaged. */ }
            }
        return result;
    });

    public static Dictionary<string,string> Read(string path)
    {
        using var file = File.OpenRead(path);
        Require(file.Length <= MaxBytes + 64 * 1024 + ArtBudget, "主题包过大。");
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        Require(zip.Entries.Count <= MaxFiles + 4, "主题包条目过多。");
        var files = new Dictionary<string,string>();
        var remaining = MaxBytes;
        var artwork = ArtBudget;
        foreach (var item in zip.Entries)
        {
            if (item.FullName is "assets/" or "pages/" or "dialogs/" or "styles/") continue;
            Require((Valid.IsMatch(item.FullName) || ApplicationFile.IsMatch(item.FullName)) && !files.ContainsKey(item.FullName), "主题包包含重复或不支持的文件。");
            bool cover = Art(item.FullName);
            if (cover) Require(item.Length <= MaxImageBytes && item.Length <= artwork, "主题封面过大。");
            else Require(item.Length <= remaining, "主题解压后不能超过 512 KiB。");
            var bytes = new byte[(int)item.Length];
            using var stream = item.Open();
            stream.ReadExactly(bytes);
            Require(stream.ReadByte() == -1, "主题文件长度有误。");
            files.Add(item.FullName, cover ? Convert.ToBase64String(bytes) : Utf8.GetString(bytes).TrimStart('\uFEFF'));
            if (cover) artwork -= bytes.Length;
            else remaining -= bytes.Length;
        }
        CheckFiles(files);
        return files;
    }

    private static void CheckFiles(Dictionary<string,string> files)
    {
        Require(files.Count <= MaxFiles && files.ContainsKey("theme.json") &&
            files.All(p => (Valid.IsMatch(p.Key) || ApplicationFile.IsMatch(p.Key)) && p.Value != null) &&
            files.Where(p => !Art(p.Key)).Sum(p => Utf8.GetByteCount(p.Value)) <= MaxBytes, "主题文件不完整或超出大小限制。");
        if (files.Keys.Any(key => ApplicationFile.IsMatch(key)))
        {
            Require(files.TryGetValue("index.html", out var index) && !string.IsNullOrWhiteSpace(index), "主题需要 index.html。");
            using var json = JsonDocument.Parse(files["theme.json"]);
            Require(json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("api", out var api)
                && api.ValueKind == JsonValueKind.Number && api.TryGetInt32(out var version) && version == 4, "独立主题需要 API 4。");
        }
        else Require(files.All(p => !Art(p.Key) || p.Key == Cover) && files.Where(p => p.Key != Cover).Sum(p => Utf8.GetByteCount(p.Value)) <= 65536, "模板主题不能超过 64 KiB。");
        Require(files.Where(p => Art(p.Key)).Sum(p => DecodeImage(p.Value).Length) <= ArtBudget, "主题图片过大。");
    }

    public static void CheckPreferences(Preferences prefs)
    {
        var favorites = prefs.FreeFavorites ?? [];
        Require(favorites.Length <= 48 && favorites.Distinct().Count() == favorites.Length &&
            favorites.All(id => id != null && Regex.IsMatch(id, @"\A[a-z][a-z0-9-]{0,47}\z")), "自由主题设置无效。");
        var items = prefs.FreeThemes ?? [];
        var ids = new HashSet<string>();
        Require(items.Length <= 32 && JsonSerializer.SerializeToUtf8Bytes(items, Disk.Json).Length <= 4 * 1024 * 1024,
            "自由主题储备已满，请先移除闲置作品。");
        foreach (var item in items)
        {
            Require(Regex.IsMatch(item.Id, @"\A[a-z][a-z0-9-]{0,47}\z") && ids.Add(item.Id) &&
                item.Values.ValueKind == JsonValueKind.Object && item.Values.GetRawText().Length <= 4096, "自由主题设置无效。");
            if (item.Files != null) CheckFiles(item.Files);
        }
        Require(prefs.FreeTheme == "" || (ids.Contains(prefs.FreeTheme) && prefs.LocalTheme == ""), "未知自由主题。");
    }

    public static void Write(string path, Dictionary<string,string> files)
    {
        CheckFiles(files);
        using var data = new MemoryStream();
        using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true))
            foreach (var pair in files)
            {
                using var output = zip.CreateEntry(pair.Key).Open();
                output.Write(Art(pair.Key) ? DecodeImage(pair.Value) : Utf8.GetBytes(pair.Value));
            }
        File.WriteAllBytes(path, data.ToArray());
    }
}
