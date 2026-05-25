using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ImageBucketLite.Services;
using ImageBucketLite.ViewModels;

namespace ImageBucketLite.Views;

public partial class MainWindow : Window
{
    private readonly ClipboardImageImportService _clipboardImageImportService = new();

    private bool _isHandlingPaste;

    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        AttachViewModelEvents();

        if (DataContext is MainWindowViewModel { IsHomeSelected: true })
        {
            FocusPastePanel();
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        AttachViewModelEvents();
    }

    private MainWindowViewModel? _attachedViewModel;

    private void AttachViewModelEvents()
    {
        if (ReferenceEquals(_attachedViewModel, DataContext))
        {
            return;
        }

        if (_attachedViewModel is not null)
        {
            _attachedViewModel.HomeFocusRequested -= OnHomeFocusRequested;
        }

        _attachedViewModel = DataContext as MainWindowViewModel;
        if (_attachedViewModel is not null)
        {
            _attachedViewModel.HomeFocusRequested += OnHomeFocusRequested;
        }
    }

    private void OnHomeFocusRequested(object? sender, EventArgs e)
    {
        FocusPastePanel();
    }

    private void FocusPastePanel()
    {
        Dispatcher.UIThread.Post(
            () => PastePanel.Focus(),
            DispatcherPriority.Loaded);
    }

    private void PastePanel_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control control)
        {
            control.Focus();
            e.Handled = true;
        }
    }

    private async void PastePanel_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.V || !IsPlatformPasteShortcut(e.KeyModifiers) || _isHandlingPaste)
        {
            return;
        }

        e.Handled = true;
        _isHandlingPaste = true;

        try
        {
            await PasteImageFromClipboardAsync();
        }
        finally
        {
            _isHandlingPaste = false;
        }
    }

    private async Task PasteImageFromClipboardAsync()
    {
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        viewModel.ReportPasteStarted();

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            viewModel.ReportPasteFailed("Clipboard unavailable");
            return;
        }

        try
        {
            var importedImage = await _clipboardImageImportService.ImportAsync(
                clipboard,
                viewModel.EffectiveBucketDirectory);
            if (importedImage is null)
            {
                viewModel.ReportPasteUnavailable();
                return;
            }

            viewModel.AddPastedImage(importedImage);
        }
        catch
        {
            viewModel.ReportPasteFailed("图片写入失败");
        }
    }

    private async void SelectCustomBucketDirectory_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        var storageProvider = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storageProvider?.CanPickFolder != true)
        {
            return;
        }

        var suggestedStartLocation = await TryGetSuggestedFolderAsync(storageProvider, viewModel.EffectiveBucketDirectory);
        var options = new FolderPickerOpenOptions
        {
            Title = "选择本地桶目录",
            AllowMultiple = false,
            SuggestedStartLocation = suggestedStartLocation
        };

        var folders = await storageProvider.OpenFolderPickerAsync(options);
        suggestedStartLocation?.Dispose();

        var selectedFolder = folders.FirstOrDefault();
        var selectedPath = selectedFolder?.Path?.LocalPath;

        foreach (var folder in folders)
        {
            folder.Dispose();
        }

        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            viewModel.SetCustomBucketDirectory(selectedPath);
        }
    }

    private async void CopyBucketPath_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            await CopyTextAsync(viewModel.EffectiveBucketDirectory, "桶位置已复制");
        }
    }

    private async void CopySettingsPath_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            await CopyTextAsync(viewModel.SettingsFilePath, "配置文件路径已复制");
        }
    }

    private async Task CopyTextAsync(string text, string successMessage)
    {
        if (DataContext is not MainWindowViewModel viewModel || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            viewModel.ShowNotification("剪贴板不可用");
            return;
        }

        await clipboard.SetTextAsync(text);
        viewModel.ShowNotification(successMessage);
    }

    private static bool IsPlatformPasteShortcut(KeyModifiers modifiers)
    {
        var requiredModifier = OperatingSystem.IsMacOS()
            ? KeyModifiers.Meta
            : KeyModifiers.Control;

        return (modifiers & requiredModifier) == requiredModifier;
    }

    private static async Task<IStorageFolder?> TryGetSuggestedFolderAsync(IStorageProvider storageProvider, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return await storageProvider.TryGetFolderFromPathAsync(path);
        }
        catch
        {
            return null;
        }
    }

}
