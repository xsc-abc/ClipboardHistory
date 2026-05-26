using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using ClipboardHistory.Models;
using ClipboardHistory.Services;

namespace ClipboardHistory.ViewModels;

public class MainViewModel : INotifyPropertyChanged
{
    private readonly DatabaseService _db;
    private readonly SettingsService _settings;
    private string _searchText = "";
    private bool _showSettings;
    private string _statusText = "";
    private List<ClipboardItem> _allItems = new();

    public ObservableCollection<ClipboardItem> Items { get; } = new();
    
    public string SearchText
    {
        get => _searchText;
        set
        {
            _searchText = value;
            OnPropertyChanged();
            ApplyFilter();
        }
    }

    public bool ShowSettings
    {
        get => _showSettings;
        set { _showSettings = value; OnPropertyChanged(); }
    }

    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnPropertyChanged(); }
    }

    public AppSettings Settings => _settings.Settings;
    // ===== 按钮选中态（点击后保持蓝色） =====
    public bool IsDay1Active => Settings.StorageDays == 1;
    public bool IsDay3Active => Settings.StorageDays == 3;
    public bool IsDay5Active => Settings.StorageDays == 5;

    public bool IsCount100Active => Settings.MaxItems == 100;
    public bool IsCount150Active => Settings.MaxItems == 150;
    public bool IsCount300Active => Settings.MaxItems == 300;

    public ICommand TogglePinCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand ClearAllCommand { get; }
    public ICommand ToggleSettingsCommand { get; }
    public ICommand SetTimeLimitCommand { get; }
    public ICommand SetCountLimitCommand { get; }

    public MainViewModel(DatabaseService db, SettingsService settings)
    {
        _db = db;
        _settings = settings;

        TogglePinCommand = new RelayCommand<ClipboardItem>(TogglePin);
        DeleteCommand = new RelayCommand<ClipboardItem>(DeleteItem);
        CopyCommand = new RelayCommand<ClipboardItem>(CopyItem);
        ClearAllCommand = new RelayCommand(ClearAll);
        ToggleSettingsCommand = new RelayCommand(() => ShowSettings = !ShowSettings);
        SetTimeLimitCommand = new RelayCommand<string>(SetTimeLimit);
        SetCountLimitCommand = new RelayCommand<string>(SetCountLimit);

        LoadItems();
    }

    public void LoadItems()
    {
        _allItems = _db.GetAll();
        ApplyFilter();
    }

    public void Refresh()
    {
        LoadItems();
    }

    private void ApplyFilter()
    {
        Items.Clear();
        var filtered = string.IsNullOrWhiteSpace(_searchText)
            ? _allItems
            : _allItems.Where(i => 
                i.ContentType == "Text" && 
                i.TextContent != null && 
                i.TextContent.Contains(_searchText, StringComparison.OrdinalIgnoreCase)).ToList();
        
        foreach (var item in filtered)
        {
            Items.Add(item);
        }
        StatusText = $"共 {Items.Count} 条记录";
    }

    private void TogglePin(ClipboardItem? item)
    {
        if (item == null) return;
        _db.TogglePin(item.Id);
        item.IsPinned = !item.IsPinned;
        // Reload to re-sort
        LoadItems();
    }

    private void DeleteItem(ClipboardItem? item)
    {
        if (item == null) return;
        _db.Delete(item.Id);
        _allItems.Remove(item);
        Items.Remove(item);
        StatusText = $"共 {Items.Count} 条记录";
    }

    private void CopyItem(ClipboardItem? item)
    {
        if (item == null) return;
        try
        {
            if (item.ContentType == "Text" && item.TextContent != null)
            {
                System.Windows.Clipboard.SetText(item.TextContent);
            }
            else if (item.ContentType == "Image" && item.ImagePath != null)
            {
                var image = ClipboardMonitorService.LoadImage(item.ImagePath);
                if (image != null)
                    System.Windows.Clipboard.SetImage(image);
            }
        }
        catch { }
    }

    private void ClearAll()
    {
        var result = System.Windows.MessageBox.Show("确定要清除所有未置顶的记录吗？", "确认", 
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        foreach (var item in _allItems.ToList())
        {
            if (!item.IsPinned)
            {
                _db.Delete(item.Id);
                _allItems.Remove(item);
            }
        }
        LoadItems();
    }

    private void SetTimeLimit(string? daysStr)
    {
        try
        {
            if (int.TryParse(daysStr, out var days))
            {
                _settings.SetTimeLimit(days);
                OnPropertyChanged(nameof(Settings));
                NotifyButtonStates();
                _db.CleanupByDays(days);
                LoadItems();
            }
        }
        catch (System.Exception ex)
        {
            System.Windows.MessageBox.Show($"设置出错：{ex.Message}", "错误", 
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }
    }

    private void SetCountLimit(string? countStr)
    {
        try
        {
            if (int.TryParse(countStr, out var count))
            {
                _settings.SetCountLimit(count);
                OnPropertyChanged(nameof(Settings));
                NotifyButtonStates();
                _db.CleanupByCount(count);
                LoadItems();
            }
        }
        catch (System.Exception ex)
        {
            System.Windows.MessageBox.Show($"设置出错：{ex.Message}", "错误", 
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }
    }

    private void NotifyButtonStates()
    {
        OnPropertyChanged(nameof(IsDay1Active));
        OnPropertyChanged(nameof(IsDay3Active));
        OnPropertyChanged(nameof(IsDay5Active));
        OnPropertyChanged(nameof(IsCount100Active));
        OnPropertyChanged(nameof(IsCount150Active));
        OnPropertyChanged(nameof(IsCount300Active));
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) => _execute();
}

public class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    private readonly Predicate<T?>? _canExecute;

    public RelayCommand(Action<T?> execute, Predicate<T?>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter)
        => _canExecute?.Invoke((T?)parameter) ?? true;

    public void Execute(object? parameter) => _execute((T?)parameter);
}


