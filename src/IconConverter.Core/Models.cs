namespace IconConverter.Core;

/// <summary>用于图标背景合成的颜色。</summary>
public readonly record struct IconColor(byte R, byte G, byte B, byte A = 255)
{
    public static readonly IconColor Transparent = new(0, 0, 0, 0);
    public static readonly IconColor Black = new(0, 0, 0);
    public static readonly IconColor White = new(255, 255, 255);
}

public sealed class IconConversionOptions
{
    public static readonly IReadOnlyList<int> DefaultSizes = new[] { 16, 24, 32, 48, 64, 128, 256 };

    public IReadOnlyList<int> Sizes { get; init; } = DefaultSizes;

    /// <summary>为空时使用透明背景。</summary>
    public IconColor? BackgroundColor { get; init; }

    /// <summary>四周留白占目标尺寸的百分比，0 表示铺满，允许范围 0 到 40。</summary>
    public double PaddingPercent { get; init; }

    public bool Overwrite { get; init; } = true;
}

public sealed record IconConversionResult(string InputPath, string? OutputPath, bool Success, string? Error);

public enum IconProgressState
{
    Started,
    Succeeded,
    Failed,
}

public sealed record IconFileProgress(string InputPath, string? OutputPath, IconProgressState State, string? Error = null);
