using System.Collections.ObjectModel;
using System.Diagnostics;
using IconConverter.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace IconConverter.App;

public sealed partial class MainWindow : Window
{
    private readonly IconConverterService _service = new();
    private readonly ObservableCollection<IconFileItem> _items = new();
    private readonly Dictionary<string, IconFileItem> _itemIndex = new(StringComparer.OrdinalIgnoreCase);
    private string? _outputDirectory;
    private string? _lastOutputDirectory;
    private CancellationTokenSource? _cts;
    private bool _isConverting;
    private int _completedCount;

    public MainWindow()
    {
        InitializeComponent();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(960, 700));
        FileList.ItemsSource = _items;
        UpdateEmptyState();
    }

    private async void OnPickFilesClick(object sender, RoutedEventArgs e)
    {
        if (_isConverting)
            return;

        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.List,
            SuggestedStartLocation = PickerLocationId.Desktop,
        };
        picker.FileTypeFilter.Add(".png");
        picker.FileTypeFilter.Add(".svg");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

        var files = await picker.PickMultipleFilesAsync();
        if (files is null || files.Count == 0)
            return;

        AddFiles(files.Select(file => file.Path));
    }

    private async void OnPickOutputDirectoryClick(object sender, RoutedEventArgs e)
    {
        if (_isConverting)
            return;

        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.Desktop,
        };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

        var folder = await picker.PickSingleFolderAsync();
        if (folder is null)
            return;

        _outputDirectory = folder.Path;
        OutputDirectoryText.Text = $"输出目录：{_outputDirectory}";
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        if (_isConverting)
            return;

        _items.Clear();
        _itemIndex.Clear();
        UpdateEmptyState();
        ProgressBar.Value = 0;
        StatusText.Text = "就绪";
    }

    private void OnRootDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "释放以添加 PNG / SVG 文件";
    }

    private async void OnRootDrop(object sender, DragEventArgs e)
    {
        if (_isConverting || !e.DataView.Contains(StandardDataFormats.StorageItems))
            return;

        var storageItems = await e.DataView.GetStorageItemsAsync();
        var paths = new List<string>();

        foreach (var item in storageItems)
        {
            if (item is StorageFile file)
            {
                paths.Add(file.Path);
            }
            else if (item is StorageFolder folder)
            {
                try
                {
                    paths.AddRange(Directory.EnumerateFiles(folder.Path, "*", SearchOption.TopDirectoryOnly));
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }

        AddFiles(paths);
    }

    private void AddFiles(IEnumerable<string> paths)
    {
        if (_isConverting)
            return;

        var added = 0;
        foreach (var rawPath in paths)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
                continue;

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(rawPath);
            }
            catch (Exception)
            {
                continue;
            }

            var extension = Path.GetExtension(fullPath);
            if (!extension.Equals(".png", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".svg", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!File.Exists(fullPath) || _itemIndex.ContainsKey(fullPath))
                continue;

            var item = new IconFileItem(fullPath);
            _itemIndex.Add(fullPath, item);
            _items.Add(item);
            added++;
        }

        UpdateEmptyState();
        if (added > 0)
            StatusText.Text = $"已添加 {added} 个文件，共 {_items.Count} 个";
    }

    private async void OnConvertClick(object sender, RoutedEventArgs e)
    {
        if (_isConverting)
            return;
        if (_items.Count == 0)
        {
            StatusText.Text = "请先添加 PNG 或 SVG 文件。";
            return;
        }

        var sizes = GetSelectedSizes();
        if (sizes.Count == 0)
        {
            StatusText.Text = "请至少选择一个输出尺寸。";
            return;
        }

        var padding = double.IsNaN(PaddingBox.Value) ? 0 : Math.Clamp(PaddingBox.Value, 0, 40);
        var options = new IconConversionOptions
        {
            Sizes = sizes,
            PaddingPercent = padding,
            Overwrite = OverwriteBox.IsChecked == true,
        };

        foreach (var item in _items)
        {
            item.Status = "待处理";
            item.Detail = item.InputPath;
        }

        _completedCount = 0;
        ProgressBar.Maximum = _items.Count;
        ProgressBar.Value = 0;
        SetBusy(true);

        _cts = new CancellationTokenSource();
        var progress = new Progress<IconFileProgress>(OnProgress);

        try
        {
            var inputs = _items.Select(item => item.InputPath).ToList();
            var results = await _service.ConvertBatchAsync(inputs, _outputDirectory, options, progress, _cts.Token);

            var succeeded = results.Count(result => result.Success);
            var failed = results.Count - succeeded;
            var lastSuccess = results.LastOrDefault(result => result.Success);
            if (lastSuccess?.OutputPath is not null)
            {
                _lastOutputDirectory = Path.GetDirectoryName(lastSuccess.OutputPath);
                OpenOutputButton.IsEnabled = true;
            }

            ProgressBar.Value = results.Count;
            StatusText.Text = failed == 0
                ? $"转换完成：成功 {succeeded} 个。"
                : $"转换完成：成功 {succeeded} 个，失败 {failed} 个。";
        }
        catch (OperationCanceledException)
        {
            foreach (var item in _items)
            {
                if (item.Status is "待处理" or "转换中…")
                    item.Status = "已取消";
            }
            StatusText.Text = "已取消转换。";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"转换出错：{ex.Message}";
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            SetBusy(false);
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        if (_cts is null)
            return;
        CancelButton.IsEnabled = false;
        StatusText.Text = "正在取消…";
        _cts.Cancel();
    }

    private void OnProgress(IconFileProgress progress)
    {
        if (!_itemIndex.TryGetValue(progress.InputPath, out var item))
            return;

        switch (progress.State)
        {
            case IconProgressState.Started:
                item.Status = "转换中…";
                item.Detail = progress.OutputPath ?? item.InputPath;
                break;
            case IconProgressState.Succeeded:
                item.Status = "成功";
                item.Detail = progress.OutputPath ?? item.InputPath;
                AdvanceProgress();
                break;
            case IconProgressState.Failed:
                item.Status = "失败";
                item.Detail = $"{progress.Error}（{item.InputPath}）";
                AdvanceProgress();
                break;
        }
    }

    private void AdvanceProgress()
    {
        _completedCount++;
        ProgressBar.Value = _completedCount;
    }

    private void OnOpenOutputClick(object sender, RoutedEventArgs e)
    {
        var directory = _lastOutputDirectory ?? _outputDirectory;
        if (string.IsNullOrEmpty(directory) && _items.Count > 0)
            directory = Path.GetDirectoryName(_items[0].InputPath);

        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            StatusText.Text = "输出目录不存在。";
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{directory}\"",
            UseShellExecute = true,
        });
    }

    private List<int> GetSelectedSizes()
    {
        var sizes = new List<int>();
        if (Size16Box.IsChecked == true) sizes.Add(16);
        if (Size24Box.IsChecked == true) sizes.Add(24);
        if (Size32Box.IsChecked == true) sizes.Add(32);
        if (Size48Box.IsChecked == true) sizes.Add(48);
        if (Size64Box.IsChecked == true) sizes.Add(64);
        if (Size128Box.IsChecked == true) sizes.Add(128);
        if (Size256Box.IsChecked == true) sizes.Add(256);
        return sizes;
    }

    private void SetBusy(bool busy)
    {
        _isConverting = busy;
        ConvertButton.IsEnabled = !busy;
        CancelButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        CancelButton.IsEnabled = busy;
        OpenOutputButton.IsEnabled = !busy && _lastOutputDirectory is not null;
    }

    private void UpdateEmptyState()
    {
        EmptyHint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
