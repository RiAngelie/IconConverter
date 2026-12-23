using SkiaSharp;
using Svg.Skia;

namespace IconConverter.Core;

internal static class IconRasterizer
{
    public static List<SKBitmap> Rasterize(
        string inputPath,
        IconConversionOptions options,
        IReadOnlyList<int> sizes,
        CancellationToken cancellationToken)
    {
        using var source = SourceImage.Load(inputPath);
        var frames = new List<SKBitmap>(sizes.Count);
        try
        {
            foreach (var size in sizes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                frames.Add(RenderFrame(source, size, options));
            }
            return frames;
        }
        catch
        {
            foreach (var frame in frames)
                frame.Dispose();
            throw;
        }
    }

    private static SKBitmap RenderFrame(SourceImage source, int size, IconConversionOptions options)
    {
        var info = new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bitmap = new SKBitmap(info);
        try
        {
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(options.BackgroundColor is { } background
                ? new SKColor(background.R, background.G, background.B, background.A)
                : SKColors.Transparent);

            var bounds = source.Bounds;
            if (bounds.Width <= 0 || bounds.Height <= 0)
                throw new InvalidOperationException("输入图像尺寸无效。");

            var margin = (float)(size * options.PaddingPercent / 100.0);
            var available = size - margin * 2f;
            if (available <= 0)
                throw new ArgumentException("留白比例过大，无法生成图标。");

            var scale = Math.Min(available / bounds.Width, available / bounds.Height);
            var drawWidth = bounds.Width * scale;
            var drawHeight = bounds.Height * scale;
            var destination = SKRect.Create(
                (size - drawWidth) / 2f,
                (size - drawHeight) / 2f,
                drawWidth,
                drawHeight);

            using var paint = new SKPaint
            {
                IsAntialias = true,
                FilterQuality = SKFilterQuality.High,
            };
            source.Draw(canvas, destination, paint);
            canvas.Flush();
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    private sealed class SourceImage : IDisposable
    {
        private readonly SKBitmap? _bitmap;
        private readonly SKSvg? _svg;
        private readonly SKPicture? _picture;

        private SourceImage(SKBitmap bitmap)
        {
            _bitmap = bitmap;
            Bounds = new SKRect(0, 0, bitmap.Width, bitmap.Height);
        }

        private SourceImage(SKSvg svg, SKPicture picture)
        {
            _svg = svg;
            _picture = picture;
            Bounds = picture.CullRect;
        }

        public SKRect Bounds { get; }

        public static SourceImage Load(string path)
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".png")
            {
                var bitmap = SKBitmap.Decode(path)
                    ?? throw new InvalidOperationException("无法解码 PNG 文件。");
                return new SourceImage(bitmap);
            }

            if (extension == ".svg")
            {
                var svg = new SKSvg();
                try
                {
                    using var stream = File.OpenRead(path);
                    svg.Load(stream);
                    var picture = svg.Picture
                        ?? throw new InvalidOperationException("无法解析 SVG 文件。");
                    return new SourceImage(svg, picture);
                }
                catch
                {
                    svg.Dispose();
                    throw;
                }
            }

            throw new NotSupportedException($"不支持的输入格式：{extension}");
        }

        public void Draw(SKCanvas canvas, SKRect destination, SKPaint paint)
        {
            if (_bitmap is not null)
            {
                canvas.DrawBitmap(_bitmap, Bounds, destination, paint);
                return;
            }

            if (_picture is not null)
            {
                canvas.Save();
                canvas.Translate(destination.Left, destination.Top);
                canvas.Scale(destination.Width / Bounds.Width, destination.Height / Bounds.Height);
                canvas.Translate(-Bounds.Left, -Bounds.Top);
                canvas.DrawPicture(_picture);
                canvas.Restore();
            }
        }

        public void Dispose()
        {
            _bitmap?.Dispose();
            _svg?.Dispose();
        }
    }
}
