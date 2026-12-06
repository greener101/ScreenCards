using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

if (args.Length != 2)
    throw new ArgumentException("Usage: IconBuilder <input.png> <output.ico>");

int[] sizes = [16, 24, 32, 48, 64, 128, 256];
using var source = new Bitmap(args[0]);
using var file = File.Create(args[1]);
using var writer = new BinaryWriter(file);

writer.Write((ushort)0);
writer.Write((ushort)1);
writer.Write((ushort)sizes.Length);

var images = new byte[sizes.Length][];
for (var i = 0; i < sizes.Length; i++)
{
    using var bitmap = new Bitmap(sizes[i], sizes[i], PixelFormat.Format32bppArgb);
    using (var graphics = Graphics.FromImage(bitmap))
    {
        graphics.Clear(Color.Transparent);
        graphics.CompositingMode = CompositingMode.SourceCopy;
        graphics.CompositingQuality = CompositingQuality.HighQuality;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.SmoothingMode = SmoothingMode.HighQuality;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.DrawImage(source, 0, 0, sizes[i], sizes[i]);
    }

    using var stream = new MemoryStream();
    bitmap.Save(stream, ImageFormat.Png);
    images[i] = stream.ToArray();
}

var offset = 6 + 16 * sizes.Length;
for (var i = 0; i < sizes.Length; i++)
{
    writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
    writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
    writer.Write((byte)0);
    writer.Write((byte)0);
    writer.Write((ushort)1);
    writer.Write((ushort)32);
    writer.Write(images[i].Length);
    writer.Write(offset);
    offset += images[i].Length;
}

foreach (var image in images) writer.Write(image);
