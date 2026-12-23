using System.Text;
using SkiaSharp;

namespace IconConverter.Core;

/// <summary>将多张位图封装为标准 ICO 文件。</summary>
public static class IcoEncoder
{
    public static void Write(Stream output, IReadOnlyList<SKBitmap> frames)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count == 0)
            throw new ArgumentException("至少需要一个图标帧。", nameof(frames));

        var ordered = frames.OrderBy(frame => frame.Width).ToArray();
        var payloads = ordered.Select(CreatePayload).ToArray();

        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        writer.Write((ushort)0); // reserved
        writer.Write((ushort)1); // type: icon
        writer.Write((ushort)ordered.Length);

        var offset = 6 + ordered.Length * 16;
        for (var i = 0; i < ordered.Length; i++)
        {
            var frame = ordered[i];
            if (frame.Width != frame.Height)
                throw new ArgumentException("ICO 帧必须为正方形。", nameof(frames));
            if (frame.Width is < 1 or > 256)
                throw new ArgumentException("ICO 尺寸必须在 1 到 256 之间。", nameof(frames));

            writer.Write((byte)(frame.Width == 256 ? 0 : frame.Width));
            writer.Write((byte)(frame.Height == 256 ? 0 : frame.Height));
            writer.Write((byte)0); // color count
            writer.Write((byte)0); // reserved
            writer.Write((ushort)1); // planes
            writer.Write((ushort)32); // bit count
            writer.Write((uint)payloads[i].Length);
            writer.Write((uint)offset);
            offset += payloads[i].Length;
        }

        foreach (var payload in payloads)
            writer.Write(payload);
    }

    private static byte[] CreatePayload(SKBitmap frame)
    {
        // 256 尺寸使用 PNG 压缩，其余尺寸使用 32 位 BGRA DIB，兼容性最好。
        return frame.Width == 256 ? CreatePngPayload(frame) : CreateDibPayload(frame);
    }

    private static byte[] CreatePngPayload(SKBitmap frame)
    {
        using var image = SKImage.FromBitmap(frame);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        if (data is null)
            throw new InvalidOperationException("PNG 编码失败。");
        return data.ToArray();
    }

    private static byte[] CreateDibPayload(SKBitmap frame)
    {
        var width = frame.Width;
        var height = frame.Height;
        var xorSize = width * height * 4;
        var maskStride = (width + 31) / 32 * 4;
        var andSize = maskStride * height;

        using var buffer = new MemoryStream(40 + xorSize + andSize);
        using var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true);

        // BITMAPINFOHEADER
        writer.Write((uint)40);
        writer.Write(width);
        writer.Write(height * 2); // XOR 位图 + AND 掩码的总高度
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write((uint)0); // BI_RGB
        writer.Write((uint)(xorSize + andSize));
        writer.Write(0);
        writer.Write(0);
        writer.Write((uint)0);
        writer.Write((uint)0);

        // XOR 位图：自下而上、BGRA、非预乘 alpha
        for (var y = height - 1; y >= 0; y--)
        {
            for (var x = 0; x < width; x++)
            {
                var color = frame.GetPixel(x, y);
                writer.Write(color.Blue);
                writer.Write(color.Green);
                writer.Write(color.Red);
                writer.Write(color.Alpha);
            }
        }

        // AND 掩码：每行按 4 字节对齐，alpha 为 0 的像素置 1
        var maskRow = new byte[maskStride];
        for (var y = height - 1; y >= 0; y--)
        {
            Array.Clear(maskRow);
            for (var x = 0; x < width; x++)
            {
                if (frame.GetPixel(x, y).Alpha == 0)
                    maskRow[x >> 3] |= (byte)(0x80 >> (x & 7));
            }
            writer.Write(maskRow);
        }

        writer.Flush();
        return buffer.ToArray();
    }
}
