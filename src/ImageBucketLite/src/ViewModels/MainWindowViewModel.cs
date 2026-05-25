using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageBucketLite.Models;
using ImageBucketLite.Services;

namespace ImageBucketLite.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private const int MaxRecentImages = 100;

    private readonly IAppSettingsStore _settingsStore;
    private readonly DispatcherTimer _configSaveToastTimer;

    [ObservableProperty]
    private AppSection _selectedSection = AppSection.Home;

    [ObservableProperty]
    private string _pasteStatus = "Ready";

    [ObservableProperty]
    private LocalBucketLocationMode _localBucketLocationMode = LocalBucketLocationMode.SystemTemp;

    [ObservableProperty]
    private string _customBucketDirectory = string.Empty;

    [ObservableProperty]
    private bool _isConfigSaveToastVisible;

    [ObservableProperty]
    private string _configSaveToastMessage = string.Empty;

    private int _nextImageSequence = 1;

    private bool _isLoadingSettings;

    public string AppTitle => "ImageBucket Lite";

    public ObservableCollection<PastedImageItem> RecentImages { get; } = [];

    public bool IsHomeSelected => SelectedSection == AppSection.Home;

    public bool IsHistorySelected => SelectedSection == AppSection.History;

    public bool IsSettingsSelected => SelectedSection == AppSection.Settings;

    public bool HasRecentImages => RecentImages.Count > 0;

    public bool IsRecentImagesEmpty => RecentImages.Count == 0;

    public string RecentSummary => $"{RecentImages.Count} / {MaxRecentImages}";

    public bool UseSystemTempBucket
    {
        get => LocalBucketLocationMode == LocalBucketLocationMode.SystemTemp;
        set
        {
            if (value)
            {
                LocalBucketLocationMode = LocalBucketLocationMode.SystemTemp;
            }
        }
    }

    public bool UseCustomBucketDirectory
    {
        get => LocalBucketLocationMode == LocalBucketLocationMode.CustomDirectory;
        set
        {
            if (value)
            {
                LocalBucketLocationMode = LocalBucketLocationMode.CustomDirectory;
            }
        }
    }

    public bool IsCustomBucketDirectorySelected => LocalBucketLocationMode == LocalBucketLocationMode.CustomDirectory;

    public string SystemTempBucketDirectory => Path.Combine(Path.GetTempPath(), "ImageBucketLite");

    public string CustomBucketDirectoryLabel => string.IsNullOrWhiteSpace(CustomBucketDirectory)
        ? "未选择目录"
        : CustomBucketDirectory;

    public string SelectedBucketLocationTitle => LocalBucketLocationMode == LocalBucketLocationMode.CustomDirectory
        ? "自定义文件目录"
        : "操作系统临时目录";

    public string SelectedBucketDirectoryLabel => LocalBucketLocationMode == LocalBucketLocationMode.CustomDirectory
        ? CustomBucketDirectoryLabel
        : SystemTempBucketDirectory;

    public string EffectiveBucketDirectory => LocalBucketLocationMode == LocalBucketLocationMode.CustomDirectory &&
        !string.IsNullOrWhiteSpace(CustomBucketDirectory)
            ? CustomBucketDirectory
            : SystemTempBucketDirectory;

    public string SettingsFilePath => _settingsStore.SettingsFilePath;

    public event EventHandler? HomeFocusRequested;

    public MainWindowViewModel(IAppSettingsStore settingsStore)
    {
        _settingsStore = settingsStore;
        _configSaveToastTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _configSaveToastTimer.Tick += (_, _) =>
        {
            _configSaveToastTimer.Stop();
            IsConfigSaveToastVisible = false;
        };

        RecentImages.CollectionChanged += (_, _) => RefreshImageCounters();

        _isLoadingSettings = true;
        var settings = _settingsStore.Load();
        LocalBucketLocationMode = settings.LocalBucketLocationMode;
        CustomBucketDirectory = settings.CustomBucketDirectory;
        _isLoadingSettings = false;
        SaveSettings(showNotification: false);
    }

    public void AddPastedImage(ImportedImage image)
    {
        RecentImages.Insert(0, new PastedImageItem(
            _nextImageSequence++,
            image.Image,
            string.IsNullOrWhiteSpace(image.SourceName) ? "Clipboard" : image.SourceName,
            image.FilePath,
            image.ContentHash,
            image.ReusedExisting,
            System.DateTimeOffset.Now));

        while (RecentImages.Count > MaxRecentImages)
        {
            RecentImages[^1].Dispose();
            RecentImages.RemoveAt(RecentImages.Count - 1);
        }

        PasteStatus = image.ReusedExisting
            ? $"复用已有图片 {RecentImages[0].Dimensions}"
            : $"已写入本地桶 {RecentImages[0].Dimensions}";
    }

    [RelayCommand]
    private void ShowHome()
    {
        SelectedSection = AppSection.Home;
    }

    [RelayCommand]
    private void ShowHistory()
    {
        SelectedSection = AppSection.History;
    }

    [RelayCommand]
    private void ShowSettings()
    {
        SelectedSection = AppSection.Settings;
    }

    [RelayCommand]
    private void ClearRecentImages()
    {
        foreach (var item in RecentImages)
        {
            item.Dispose();
        }

        RecentImages.Clear();
        PasteStatus = "Ready";
    }

    [RelayCommand]
    private void SelectSystemTempBucket()
    {
        LocalBucketLocationMode = LocalBucketLocationMode.SystemTemp;
    }

    [RelayCommand]
    private void SelectCustomBucketDirectoryMode()
    {
        LocalBucketLocationMode = LocalBucketLocationMode.CustomDirectory;
    }

    public void ReportPasteStarted()
    {
        PasteStatus = "Reading clipboard";
    }

    public void ReportPasteUnavailable()
    {
        PasteStatus = "No image in clipboard";
    }

    public void ReportPasteFailed(string message)
    {
        PasteStatus = message;
    }

    public void ShowNotification(string message)
    {
        ShowConfigSaveToast(message);
    }

    public void SetCustomBucketDirectory(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        CustomBucketDirectory = directory;
        LocalBucketLocationMode = LocalBucketLocationMode.CustomDirectory;
    }

    partial void OnSelectedSectionChanged(AppSection value)
    {
        OnPropertyChanged(nameof(IsHomeSelected));
        OnPropertyChanged(nameof(IsHistorySelected));
        OnPropertyChanged(nameof(IsSettingsSelected));

        if (value == AppSection.Home)
        {
            HomeFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    partial void OnLocalBucketLocationModeChanged(LocalBucketLocationMode value)
    {
        OnPropertyChanged(nameof(UseSystemTempBucket));
        OnPropertyChanged(nameof(UseCustomBucketDirectory));
        OnPropertyChanged(nameof(IsCustomBucketDirectorySelected));
        OnPropertyChanged(nameof(SelectedBucketLocationTitle));
        OnPropertyChanged(nameof(SelectedBucketDirectoryLabel));
        OnPropertyChanged(nameof(EffectiveBucketDirectory));
        SaveSettings();
    }

    partial void OnCustomBucketDirectoryChanged(string value)
    {
        OnPropertyChanged(nameof(CustomBucketDirectoryLabel));
        OnPropertyChanged(nameof(SelectedBucketDirectoryLabel));
        OnPropertyChanged(nameof(EffectiveBucketDirectory));
        SaveSettings();
    }

    private void RefreshImageCounters()
    {
        OnPropertyChanged(nameof(HasRecentImages));
        OnPropertyChanged(nameof(IsRecentImagesEmpty));
        OnPropertyChanged(nameof(RecentSummary));
    }

    private void SaveSettings(bool showNotification = true)
    {
        if (_isLoadingSettings)
        {
            return;
        }

        var saved = _settingsStore.Save(new AppSettings(LocalBucketLocationMode, CustomBucketDirectory));
        if (saved && showNotification)
        {
            ShowConfigSaveToast("配置写入成功");
        }
    }

    private void ShowConfigSaveToast(string message)
    {
        ConfigSaveToastMessage = message;
        IsConfigSaveToastVisible = true;
        _configSaveToastTimer.Stop();
        _configSaveToastTimer.Start();
    }
}
