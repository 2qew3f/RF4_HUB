using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Rf4.Ofcm.LocalPortrait;
using static Rf4Hub.Guard;

namespace Rf4Hub;

internal sealed partial class HubForm
{
    private static object PortraitPreview(string key, byte[] png) =>
        new { key, url = "data:image/png;base64," + Convert.ToBase64String(png) };

    private static object? ReadPortrait(string key)
    {
        Disk.NoLinks(PortraitFile.Folder);
        var png = PortraitFile.Read(key);
        return png == null ? null : PortraitPreview(key, png);
    }

    private object? PickPortrait()
    {
        using var picker = new OpenFileDialog { Filter = "PNG |*.png", CheckFileExists = true };
        if (picker.ShowDialog(this) != DialogResult.OK) return null;
        using var stream = File.OpenRead(Disk.Input(picker.FileName));
        var png = NormalizePortrait(stream);
        var key = PortraitFile.Digest(png);
        var path = Path.Combine(PortraitFile.Folder, key + ".png");
        Disk.NoLinks(path);
        Directory.CreateDirectory(PortraitFile.Folder);
        var temp = Path.Combine(PortraitFile.Folder, NewId() + ".tmp");
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(png);
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return PortraitPreview(key, png);
    }

    private static byte[] NormalizePortrait(Stream stream)
    {
        Require(stream.Length is >= 24 and <= 8 * 1024 * 1024, "请选择不超过 8 MB 的 PNG 图片。");
        var header = new byte[24];
        stream.ReadExactly(header);
        byte[] png;
        try
        {
            var (width, height) = PortraitFile.Dimensions(header);
            Require(width is > 0 and <= 4096 && height is > 0 and <= 4096, "头像宽高均不能超过 4096 像素。");
            stream.Position = 0;
            using var source = Image.FromStream(stream, false, true);
            Require(source.Width == width && source.Height == height && source.RawFormat.Guid == ImageFormat.Png.Guid,
                "请选择有效的 PNG 图片。");
            using var image = new Bitmap(PortraitFile.Size, PortraitFile.Size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(image))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                var side = Math.Min(width, height);
                g.DrawImage(source, new Rectangle(0, 0, image.Width, image.Height),
                    (width - side) / 2, (height - side) / 2, side, side, GraphicsUnit.Pixel);
            }
            using var output = new MemoryStream();
            image.Save(output, ImageFormat.Png);
            png = output.ToArray();
        }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or OutOfMemoryException)
        {
            throw new HubError("请选择有效的 PNG 图片。");
        }
        return png;
    }
}
