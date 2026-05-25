using System.Collections.ObjectModel;
using System.Security.Cryptography;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageBucketLite.Models;
using ImageBucketLite.Services;

namespace ImageBucketLite.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly IAppSettingsStore _settingsStore;
    private readonly DispatcherTimer _configSaveToastTimer;

    [ObservableProperty]
    private AppSection _selectedSection = AppSection.Home;

    [ObservableProperty]
    private string _pasteStatus = "Ready";

    [ObservableProperty]
    private bool _isPastePanelFocused;

    [ObservableProperty]
    private LocalBucketLocationMode _localBucketLocationMode = LocalBucketLocationMode.SystemTemp;

    [ObservableProperty]
    private string _customBucketDirectory = string.Empty;

    [ObservableProperty]
    private bool _isConfigSaveToastVisible;

    [ObservableProperty]
    private string _configSaveToastMessage = string.Empty;

    [ObservableProperty]
    private bool _isLargeImagePreviewVisible;

    [ObservableProperty]
    private Bitmap? _largeImagePreviewImage;

    [ObservableProperty]
    private string _largeImagePreviewTitle = string.Empty;

    [ObservableProperty]
    private string _largeImagePreviewPath = string.Empty;

    private int _nextImageSequence = 1;

    private bool _isLoadingSettings;

    public string AppTitle => "ImageBucket Lite";

    public ObservableCollection<PastedImageItem> RecentImages { get; } = [];

    public bool IsHomeSelected => SelectedSection == AppSection.Home;

    public bool IsSettingsSelected => SelectedSection == AppSection.Settings;

    public bool HasRecentImages => RecentImages.Count > 0;

    public bool IsRecentImagesEmpty => RecentImages.Count == 0;

    public string RecentSummary => $"{RecentImages.Count} 张";

    public string PasteShortcutText => OperatingSystem.IsMacOS()
        ? "CMD+v 粘贴图片"
        : "CTRL+v 粘贴图片";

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

    public PastedImageAddResult AddPastedImage(ImportedImage image)
    {
        var existingImage = FindExistingImageByHash(image.ContentHash);
        if (existingImage is not null)
        {
            image.Image.Dispose();
            PasteStatus = $"检测到重复图片 {existingImage.Dimensions}";
            return new PastedImageAddResult(existingImage, IsDuplicate: true);
        }

        var pastedImage = new PastedImageItem(
            _nextImageSequence++,
            image.Image,
            string.IsNullOrWhiteSpace(image.SourceName) ? "Clipboard" : image.SourceName,
            image.FilePath,
            image.ContentHash,
            image.ReusedExisting,
            System.DateTimeOffset.Now);

        RecentImages.Insert(0, pastedImage);

        PasteStatus = image.ReusedExisting
            ? $"复用已有图片 {pastedImage.Dimensions}"
            : $"已写入本地桶 {pastedImage.Dimensions}";

        return new PastedImageAddResult(pastedImage, IsDuplicate: false);
    }

    [RelayCommand]
    private void ShowHome()
    {
        SelectedSection = AppSection.Home;
    }

    [RelayCommand]
    private void ShowSettings()
    {
        SelectedSection = AppSection.Settings;
    }

    [RelayCommand]
    private void ClearRecentImages()
    {
        CloseLargeImagePreview();

        foreach (var item in RecentImages)
        {
            item.Dispose();
        }

        RecentImages.Clear();
        PasteStatus = "Ready";
    }

    [RelayCommand]
    private async Task RefreshBucketImages()
    {
        PasteStatus = "正在刷新本地桶";

        var bucketDirectory = EffectiveBucketDirectory;
        var scanResult = await Task.Run(() => ScanBucketImages(bucketDirectory));
        var refreshedImages = new List<PastedImageItem>();
        var skippedBitmapCount = 0;
        var sequence = 1;

        foreach (var candidate in scanResult.Images)
        {
            try
            {
                refreshedImages.Add(new PastedImageItem(
                    sequence++,
                    new Avalonia.Media.Imaging.Bitmap(candidate.FilePath),
                    candidate.FilePath,
                    candidate.FilePath,
                    candidate.ContentHash,
                    reusedExisting: true,
                    candidate.LastWriteTime));
            }
            catch
            {
                skippedBitmapCount++;
            }
        }

        ReplaceRecentImages(refreshedImages);
        _nextImageSequence = sequence;

        var skippedCount = scanResult.FailedCount + skippedBitmapCount;
        if (RecentImages.Count == 0 && skippedCount == 0)
        {
            PasteStatus = "本地桶暂无图片";
            return;
        }

        PasteStatus = skippedCount == 0 && scanResult.DuplicateCount == 0
            ? $"已刷新 {RecentImages.Count} 张"
            : $"已刷新 {RecentImages.Count} 张，去重 {scanResult.DuplicateCount} 张，跳过 {skippedCount} 个文件";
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

    public void OpenLargeImagePreview(PastedImageItem item)
    {
        try
        {
            var largeImage = new Bitmap(item.FilePath);
            DisposeLargeImagePreview();
            LargeImagePreviewImage = largeImage;
            LargeImagePreviewTitle = item.DisplayName;
            LargeImagePreviewPath = item.FilePath;
            IsLargeImagePreviewVisible = true;
        }
        catch
        {
            ShowNotification("大图打开失败");
        }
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

    [RelayCommand]
    private void CloseLargeImagePreview()
    {
        IsLargeImagePreviewVisible = false;
        LargeImagePreviewTitle = string.Empty;
        LargeImagePreviewPath = string.Empty;
        DisposeLargeImagePreview();
    }

    private void RefreshImageCounters()
    {
        OnPropertyChanged(nameof(HasRecentImages));
        OnPropertyChanged(nameof(IsRecentImagesEmpty));
        OnPropertyChanged(nameof(RecentSummary));
    }

    private PastedImageItem? FindExistingImageByHash(string contentHash)
    {
        if (string.IsNullOrWhiteSpace(contentHash))
        {
            return null;
        }

        return RecentImages.FirstOrDefault(image =>
            string.Equals(image.ContentHash, contentHash, StringComparison.OrdinalIgnoreCase));
    }

    private void ReplaceRecentImages(IReadOnlyList<PastedImageItem> images)
    {
        CloseLargeImagePreview();

        var oldImages = RecentImages.ToList();

        RecentImages.Clear();
        foreach (var image in images)
        {
            RecentImages.Add(image);
        }

        foreach (var image in oldImages)
        {
            image.Dispose();
        }
    }

    private static BucketImageScanResult ScanBucketImages(string bucketDirectory)
    {
        if (string.IsNullOrWhiteSpace(bucketDirectory) || !Directory.Exists(bucketDirectory))
        {
            return new BucketImageScanResult([], DuplicateCount: 0, FailedCount: 0);
        }

        List<string> filePaths;
        try
        {
            filePaths = Directory.EnumerateFiles(bucketDirectory)
                .Where(IsSupportedImageFile)
                .OrderByDescending(GetFileLastWriteTimeUtc)
                .ToList();
        }
        catch
        {
            return new BucketImageScanResult([], DuplicateCount: 0, FailedCount: 1);
        }

        var images = new List<BucketImageCandidate>();
        var contentHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var duplicateCount = 0;
        var failedCount = 0;

        foreach (var filePath in filePaths)
        {
            try
            {
                var contentHash = ComputeFileHash(filePath);
                if (!contentHashes.Add(contentHash))
                {
                    duplicateCount++;
                    continue;
                }

                images.Add(new BucketImageCandidate(filePath, contentHash, GetFileLastWriteTime(filePath)));
            }
            catch
            {
                failedCount++;
            }
        }

        return new BucketImageScanResult(images, duplicateCount, failedCount);
    }

    private static bool IsSupportedImageFile(string filePath)
    {
        return ClipboardImageImportService.SupportedImageExtensions.Contains(Path.GetExtension(filePath));
    }

    private static DateTime GetFileLastWriteTimeUtc(string filePath)
    {
        try
        {
            return File.GetLastWriteTimeUtc(filePath);
        }
        catch
        {
            return DateTime.MinValue;
        }
    }

    private static DateTimeOffset GetFileLastWriteTime(string filePath)
    {
        try
        {
            return new DateTimeOffset(File.GetLastWriteTime(filePath));
        }
        catch
        {
            return DateTimeOffset.Now;
        }
    }

    private static string ComputeFileHash(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        var hash = MD5.HashData(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private void DisposeLargeImagePreview()
    {
        LargeImagePreviewImage?.Dispose();
        LargeImagePreviewImage = null;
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

    private sealed record BucketImageCandidate(
        string FilePath,
        string ContentHash,
        DateTimeOffset LastWriteTime);

    private sealed record BucketImageScanResult(
        IReadOnlyList<BucketImageCandidate> Images,
        int DuplicateCount,
        int FailedCount);

    public sealed record PastedImageAddResult(
        PastedImageItem Item,
        bool IsDuplicate);
}
