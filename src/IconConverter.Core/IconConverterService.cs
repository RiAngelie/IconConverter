namespace IconConverter.Core;

public sealed class IconConverterService
{
    /// <summary>转换单个文件，失败信息通过返回值返回，取消操作会抛出 OperationCanceledException。</summary>
    public IconConversionResult Convert(
        string inputPath,
        string outputPath,
        IconConversionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new IconConversionOptions();
        int[] sizes;
        try
        {
            sizes = ValidateOptions(options);
        }
        catch (Exception ex)
        {
            return new IconConversionResult(inputPath, outputPath, false, ex.Message);
        }

        try
        {
            if (!File.Exists(inputPath))
                throw new FileNotFoundException("找不到输入文件。", inputPath);
            if (!options.Overwrite && File.Exists(outputPath))
                throw new IOException("目标文件已存在，且未启用覆盖。");

            var fullOutputPath = Path.GetFullPath(outputPath);
            var outputDirectory = Path.GetDirectoryName(fullOutputPath);
            if (!string.IsNullOrEmpty(outputDirectory))
                Directory.CreateDirectory(outputDirectory);

            var frames = IconRasterizer.Rasterize(inputPath, options, sizes, cancellationToken);
            try
            {
                using var buffer = new MemoryStream();
                IcoEncoder.Write(buffer, frames);
                File.WriteAllBytes(fullOutputPath, buffer.ToArray());
            }
            finally
            {
                foreach (var frame in frames)
                    frame.Dispose();
            }

            return new IconConversionResult(inputPath, fullOutputPath, true, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new IconConversionResult(inputPath, outputPath, false, ex.Message);
        }
    }

    /// <summary>
    /// 批量转换文件。outputDirectory 为空时输出到各输入文件所在目录；
    /// 同批次内同名源文件会自动追加序号，避免互相覆盖。
    /// </summary>
    public async Task<IReadOnlyList<IconConversionResult>> ConvertBatchAsync(
        IReadOnlyList<string> inputPaths,
        string? outputDirectory,
        IconConversionOptions? options = null,
        IProgress<IconFileProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);
        options ??= new IconConversionOptions();
        ValidateOptions(options);

        var targets = ResolveOutputPaths(inputPaths, outputDirectory);
        var results = new IconConversionResult[inputPaths.Count];
        var parallelism = Math.Clamp(Environment.ProcessorCount, 1, 4);

        await Parallel.ForEachAsync(
            Enumerable.Range(0, inputPaths.Count),
            new ParallelOptions
            {
                MaxDegreeOfParallelism = parallelism,
                CancellationToken = cancellationToken,
            },
            (index, token) =>
            {
                var inputPath = inputPaths[index];
                var targetPath = targets[index];
                progress?.Report(new IconFileProgress(inputPath, targetPath, IconProgressState.Started));

                var result = Convert(inputPath, targetPath, options, token);
                results[index] = result;

                progress?.Report(result.Success
                    ? new IconFileProgress(inputPath, result.OutputPath, IconProgressState.Succeeded)
                    : new IconFileProgress(inputPath, targetPath, IconProgressState.Failed, result.Error));

                return ValueTask.CompletedTask;
            });

        return results;
    }

    private static int[] ValidateOptions(IconConversionOptions options)
    {
        if (options.Sizes is null || options.Sizes.Count == 0)
            throw new ArgumentException("至少需要选择一个图标尺寸。", nameof(options));

        var sizes = options.Sizes.Distinct().OrderBy(size => size).ToArray();
        if (sizes.Any(size => size is < 1 or > 256))
            throw new ArgumentException("图标尺寸必须在 1 到 256 之间。", nameof(options));
        if (options.PaddingPercent is < 0 or > 40)
            throw new ArgumentException("留白比例必须在 0 到 40 之间。", nameof(options));

        return sizes;
    }

    private static string[] ResolveOutputPaths(IReadOnlyList<string> inputPaths, string? outputDirectory)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new string[inputPaths.Count];

        for (var i = 0; i < inputPaths.Count; i++)
        {
            var inputPath = inputPaths[i];
            var directory = string.IsNullOrWhiteSpace(outputDirectory)
                ? Path.GetDirectoryName(Path.GetFullPath(inputPath)) ?? Environment.CurrentDirectory
                : Path.GetFullPath(outputDirectory);
            var stem = Path.GetFileNameWithoutExtension(inputPath);
            var candidate = Path.Combine(directory, stem + ".ico");
            var suffix = 2;
            while (!used.Add(candidate))
                candidate = Path.Combine(directory, $"{stem} ({suffix++}).ico");
            targets[i] = candidate;
        }

        return targets;
    }
}
