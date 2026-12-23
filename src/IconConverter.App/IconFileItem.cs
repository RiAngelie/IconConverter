using System.ComponentModel;

namespace IconConverter.App;

public sealed class IconFileItem : INotifyPropertyChanged
{
    private string _status = "待处理";
    private string _detail;

    public IconFileItem(string inputPath)
    {
        InputPath = inputPath;
        _detail = inputPath;
    }

    public string InputPath { get; }

    public string FileName => Path.GetFileName(InputPath);

    public string Status
    {
        get => _status;
        set
        {
            if (_status == value)
                return;
            _status = value;
            OnPropertyChanged(nameof(Status));
        }
    }

    public string Detail
    {
        get => _detail;
        set
        {
            if (_detail == value)
                return;
            _detail = value;
            OnPropertyChanged(nameof(Detail));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
