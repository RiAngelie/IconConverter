using System.Runtime.InteropServices;
using IconConverter.Core;
using SkiaSharp;
using Xunit;

namespace IconConverter.Core.Tests;

public sealed class IconConverterTests
{
    [Fact]
    public void Png_Converts_To_MultiSize_Ico_With_Valid_Frames()
    {
        using var temp = new TempDirectory();
        var input = Path.Combine(temp.Path, "logo.png");
        var output = Path.Combine(temp.Path, "logo.ico");
        CreateTestPng(input, 256, 256);

        var service = new IconConverterService();
        var result = service.Convert(input, output, new IconConversionOptions
        {
            Sizes = new[] { 16, 32, 48, 256 },
        });

        Assert.True(result.Success, result.Error);
        Assert.True(File.Exists(output));

        var entries = ReadIco(output);
        Assert.Equal(new[] { 16, 32, 48, 256 }, entries.Select(entry => entry.Width).ToArray());
        Assert.All(entries, entry =>
        {
            Assert.Equal(entry.Width, entry.Height);
            Assert.Equal((ushort)1, entry.Planes);
            Assert.Equal((ushort)32, entry.BitCount);
        });

        // 256 帧必须是 PNG 数据
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, entries[3].Payload.Take(4).ToArray());
        using (var decoded = SKBitmap.Decode(entries[3].Payload))
        {
            Assert.Equal(256, decoded.Width);
            var center = decoded.GetPixel(128, 128);
            Assert.Equal(255, center.Alpha);
            Assert.Equal(255, center.Red);
            Assert.Equal(0, center.Green);
            Assert.Equal(0, decoded.GetPixel(0, 0).Alpha);
        }

        // 小于 256 的帧使用 DIB
        foreach (var entry in entries.Take(3))
        {
            Assert.Equal(40, BitConverter.ToInt32(entry.Payload, 0));
            Assert.Equal(entry.Width * 2, BitConverter.ToInt32(entry.Payload, 8));

            var center = ReadDibPixel(entry.Payload, entry.Width, entry.Height, entry.Width / 2, entry.Height / 2);
            Assert.Equal(255, center.A);
            Assert.Equal(255, center.R);
            Assert.Equal(0, center.G);

            var corner = ReadDibPixel(entry.Payload, entry.Width, entry.Height, 0, 0);
            Assert.Equal(0, corner.A);
        }

        // Windows 图标加载器能够解析该 ICO
        Assert.True(WindowsIconLoader.CanLoad(output), "LoadImage(16/32 默认尺寸) 解析失败");
        Assert.True(WindowsIconLoader.CanLoad(output, 256), "LoadImage(256) 解析失败");
    }

    [Fact]
    public void Svg_Converts_To_MultiSize_Ico_With_Transparent_Background()
    {
        using var temp = new TempDirectory();
        var input = Path.Combine(temp.Path, "mark.svg");
        File.WriteAllText(
            input,
            """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24">
              <rect x="2" y="2" width="20" height="20" fill="#ff0000" />
            </svg>
            """);
        var output = Path.Combine(temp.Path, "mark.ico");

        var service = new IconConverterService();
        var result = service.Convert(input, output, new IconConversionOptions
        {
            Sizes = new[] { 16, 32, 256 },
        });

        Assert.True(result.Success, result.Error);
        Assert.True(File.Exists(output));

        var entries = ReadIco(output);
        Assert.Equal(3, entries.Count);

        using (var big = SKBitmap.Decode(entries[2].Payload))
        {
            Assert.Equal(256, big.Width);
            var center = big.GetPixel(128, 128);
            Assert.True(center.Alpha > 200);
            Assert.True(center.Red > 200);
            Assert.True(center.Green < 50);
            Assert.Equal(0, big.GetPixel(0, 0).Alpha);
        }

        var smallCenter = ReadDibPixel(entries[0].Payload, 16, 16, 8, 8);
        Assert.Equal(255, smallCenter.A);
        Assert.True(smallCenter.R > 200);
        Assert.True(smallCenter.G < 50);

        Assert.True(WindowsIconLoader.CanLoad(output), "Windows 无法加载 SVG 转换得到的 ICO");
        Assert.True(WindowsIconLoader.CanLoad(output, 256), "Windows 无法加载 256 尺寸帧");
    }

    [Fact]
    public void Padding_And_BackgroundColor_Are_Applied()
    {
        using var temp = new TempDirectory();
        var input = Path.Combine(temp.Path, "square.png");
        var output = Path.Combine(temp.Path, "square.ico");
        CreateTestPng(input, 64, 64);

        var service = new IconConverterService();
        var result = service.Convert(input, output, new IconConversionOptions
        {
            Sizes = new[] { 32 },
            PaddingPercent = 25,
            BackgroundColor = IconColor.White,
        });

        Assert.True(result.Success, result.Error);
        var entry = Assert.Single(ReadIco(output));

        var corner = ReadDibPixel(entry.Payload, 32, 32, 0, 0);
        Assert.Equal(255, corner.A);
        Assert.Equal(255, corner.R);
        Assert.Equal(255, corner.G);
        Assert.Equal(255, corner.B);

        var center = ReadDibPixel(entry.Payload, 32, 32, 16, 16);
        Assert.Equal(255, center.A);
        Assert.Equal(255, center.R);
        Assert.Equal(0, center.G);
    }

    [Fact]
    public void Does_Not_Overwrite_When_Disabled()
    {
        using var temp = new TempDirectory();
        var input = Path.Combine(temp.Path, "keep.png");
        var output = Path.Combine(temp.Path, "keep.ico");
        CreateTestPng(input, 32, 32);
        File.WriteAllText(output, "old");

        var service = new IconConverterService();
        var result = service.Convert(input, output, new IconConversionOptions
        {
            Sizes = new[] { 16 },
            Overwrite = false,
        });

        Assert.False(result.Success);
        Assert.Contains("已存在", result.Error);
        Assert.Equal("old", File.ReadAllText(output));
    }

    [Fact]
    public async Task Batch_ResolvesDuplicateNames_AndReportsProgress()
    {
        using var temp = new TempDirectory();
        var pngInput = Path.Combine(temp.Path, "a.png");
        var svgInput = Path.Combine(temp.Path, "a.svg");
        var missingInput = Path.Combine(temp.Path, "missing.png");
        CreateTestPng(pngInput, 32, 32);
        File.WriteAllText(
            svgInput,
            """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24">
              <circle cx="12" cy="12" r="10" fill="#0066ff" />
            </svg>
            """);

        var service = new IconConverterService();
        var progress = new CollectingProgress();
        var results = await service.ConvertBatchAsync(
            new[] { pngInput, svgInput, missingInput },
            temp.Path,
            new IconConversionOptions { Sizes = new[] { 16, 32 } },
            progress);

        Assert.Equal(3, results.Count);
        Assert.True(results[0].Success, results[0].Error);
        Assert.True(results[1].Success, results[1].Error);
        Assert.False(results[2].Success);
        Assert.Contains("找不到", results[2].Error);

        Assert.EndsWith("a.ico", results[0].OutputPath);
        Assert.EndsWith("a (2).ico", results[1].OutputPath);
        Assert.NotEqual(results[0].OutputPath, results[1].OutputPath);
        Assert.True(File.Exists(results[0].OutputPath));
        Assert.True(File.Exists(results[1].OutputPath));

        Assert.Equal(3, progress.Events.Count(e => e.State == IconProgressState.Started));
        Assert.Equal(2, progress.Events.Count(e => e.State == IconProgressState.Succeeded));
        Assert.Single(progress.Events, e => e.State == IconProgressState.Failed);
    }

    internal static void CreateTestPng(string path, int width, int height)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            using var paint = new SKPaint { Color = SKColors.Red, IsAntialias = false };
            var margin = width / 8f;
            canvas.DrawRect(margin, margin, width - margin * 2, height - margin * 2, paint);
            canvas.Flush();
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    private static List<IcoEntry> ReadIco(string path)
    {
        var bytes = File.ReadAllBytes(path);
        using var reader = new BinaryReader(new MemoryStream(bytes));

        Assert.Equal((ushort)0, reader.ReadUInt16());
        Assert.Equal((ushort)1, reader.ReadUInt16());
        var count = reader.ReadUInt16();
        Assert.True(count > 0);

        var entries = new List<IcoEntry>(count);
        for (var i = 0; i < count; i++)
        {
            var width = reader.ReadByte();
            var height = reader.ReadByte();
            _ = reader.ReadByte(); // color count
            _ = reader.ReadByte(); // reserved
            var planes = reader.ReadUInt16();
            var bitCount = reader.ReadUInt16();
            var size = reader.ReadUInt32();
            var offset = reader.ReadUInt32();

            var actualWidth = width == 0 ? 256 : width;
            var actualHeight = height == 0 ? 256 : height;
            var length = (int)size;
            Assert.InRange((long)offset + length, 0L, (long)bytes.Length);

            var payload = new byte[length];
            Array.Copy(bytes, (int)offset, payload, 0, length);
            entries.Add(new IcoEntry(actualWidth, actualHeight, planes, bitCount, payload, offset));
        }

        return entries;
    }

    private static (byte B, byte G, byte R, byte A) ReadDibPixel(byte[] payload, int width, int height, int x, int y)
    {
        var rowStride = width * 4;
        var row = height - 1 - y;
        var offset = 40 + row * rowStride + x * 4;
        return (payload[offset], payload[offset + 1], payload[offset + 2], payload[offset + 3]);
    }

    private sealed record IcoEntry(int Width, int Height, ushort Planes, ushort BitCount, byte[] Payload, uint Offset);

    private sealed class CollectingProgress : IProgress<IconFileProgress>
    {
        private readonly object _gate = new();

        public List<IconFileProgress> Events { get; } = new();

        public void Report(IconFileProgress value)
        {
            lock (_gate)
                Events.Add(value);
        }
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "IconConverterTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch
            {
                // 测试清理失败不影响测试结果
            }
        }
    }
}

internal static class WindowsIconLoader
{
    private const uint ImageIcon = 1;
    private const uint LoadFromFile = 0x00000010;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImage(IntPtr hInst, string name, uint type, int cx, int cy, uint fuLoad);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static bool CanLoad(string path, int size = 0)
    {
        var handle = LoadImage(IntPtr.Zero, path, ImageIcon, size, size, LoadFromFile);
        if (handle == IntPtr.Zero)
            return false;
        DestroyIcon(handle);
        return true;
    }
}
