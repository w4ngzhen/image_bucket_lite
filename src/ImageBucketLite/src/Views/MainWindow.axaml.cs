using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ImageBucketLite.Models;
using ImageBucketLite.Services;
using ImageBucketLite.ViewModels;

namespace ImageBucketLite.Views;

public partial class MainWindow : Window
{
    private const double MinLargePreviewScale = 1.0;
    private const double MaxLargePreviewScale = 8.0;
    private const double LargePreviewZoomStep = 1.15;

    private readonly ClipboardImageImportService _clipboardImageImportService = new();

    private bool _isHandlingPaste;
    private bool _isDraggingLargePreview;
    private double _largePreviewScale = MinLargePreviewScale;
    private double _largePreviewOffsetX;
    private double _largePreviewOffsetY;
    private Point _lastLargePreviewPointerPosition;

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

    private void PastePanel_OnGotFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.IsPastePanelFocused = true;
        }
    }

    private void PastePanel_OnLostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.IsPastePanelFocused = false;
        }
    }

    private void PastePanel_OnPointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is Control control)
        {
            control.Focus();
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
            var importResult = await _clipboardImageImportService.ImportAsync(
                clipboard,
                viewModel.EffectiveBucketDirectory);

            if (importResult.Status == ClipboardImageImportStatus.UnsupportedData)
            {
                viewModel.ReportPasteFailed("非图片文件/数据，不支持粘贴");
                return;
            }

            var importedImage = importResult.Image;
            if (importedImage is null)
            {
                viewModel.ReportPasteUnavailable();
                return;
            }

            var addResult = viewModel.AddPastedImage(importedImage);
            if (addResult.IsDuplicate)
            {
                LocateRecentItem(addResult.Item);
                await WritePathToClipboardAsync(
                    clipboard,
                    addResult.Item.FilePath,
                    "检测到重复图片，文件路径已写入剪贴板",
                    "检测到重复图片，文件路径写入剪贴板失败");
                return;
            }

            try
            {
                await clipboard.SetTextAsync(importedImage.FilePath);
                viewModel.ShowNotification("文件路径已写入剪贴板");
            }
            catch
            {
                viewModel.ShowNotification("文件路径写入剪贴板失败");
            }
        }
        catch
        {
            viewModel.ReportPasteFailed("图片写入失败");
        }
    }

    private void LocateRecentItem(PastedImageItem item)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.SelectedSection = AppSection.Home;
        }

        item.IsHighlighted = true;

        Dispatcher.UIThread.Post(
            () =>
            {
                RecentItemsControl.ScrollIntoView(item);
                if (RecentItemsControl.ContainerFromItem(item) is Control container)
                {
                    container.BringIntoView();
                }
            },
            DispatcherPriority.Loaded);

        _ = ClearItemHighlightAsync(item);
    }

    private static async Task ClearItemHighlightAsync(PastedImageItem item)
    {
        await Task.Delay(TimeSpan.FromSeconds(2));
        await Dispatcher.UIThread.InvokeAsync(() => item.IsHighlighted = false);
    }

    private async Task WritePathToClipboardAsync(
        IClipboard clipboard,
        string filePath,
        string successMessage,
        string failureMessage)
    {
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        try
        {
            await clipboard.SetTextAsync(filePath);
            viewModel.ShowNotification(successMessage);
        }
        catch
        {
            viewModel.ShowNotification(failureMessage);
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

    private async void Thumbnail_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount < 2 ||
            IsPreviewButtonEvent(e) ||
            sender is not Control control ||
            control.DataContext is not PastedImageItem item)
        {
            return;
        }

        e.Handled = true;
        await CopyTextAsync(item.FilePath, "复制路径成功");
    }

    private void OpenLargeImage_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control &&
            control.DataContext is PastedImageItem item &&
            DataContext is MainWindowViewModel viewModel)
        {
            e.Handled = true;
            viewModel.OpenLargeImagePreview(item);
            ResetLargePreviewViewport();
        }
    }

    private void LargeImageBackdrop_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel &&
            viewModel.CloseLargeImagePreviewCommand.CanExecute(null))
        {
            e.Handled = true;
            viewModel.CloseLargeImagePreviewCommand.Execute(null);
        }
    }

    private void LargeImagePanel_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private static bool IsPreviewButtonEvent(RoutedEventArgs e)
    {
        return e.Source is Visual visual && visual.FindAncestorOfType<Button>(true) is not null;
    }

    private void LargePreviewFrame_OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { IsLargeImagePreviewVisible: true })
        {
            return;
        }

        var wheelY = e.Delta.Y;
        if (Math.Abs(wheelY) < 0.01)
        {
            return;
        }

        var oldScale = _largePreviewScale;
        var zoomFactor = wheelY > 0 ? LargePreviewZoomStep : 1 / LargePreviewZoomStep;
        var newScale = Math.Clamp(oldScale * zoomFactor, MinLargePreviewScale, MaxLargePreviewScale);
        if (Math.Abs(newScale - oldScale) < 0.001)
        {
            return;
        }

        if (newScale <= MinLargePreviewScale)
        {
            ResetLargePreviewViewport();
            e.Handled = true;
            return;
        }

        var pointerPosition = e.GetPosition(LargePreviewFrame);
        var scaleRatio = newScale / oldScale;
        _largePreviewOffsetX = pointerPosition.X - ((pointerPosition.X - _largePreviewOffsetX) * scaleRatio);
        _largePreviewOffsetY = pointerPosition.Y - ((pointerPosition.Y - _largePreviewOffsetY) * scaleRatio);
        _largePreviewScale = newScale;

        UpdateLargePreviewTransform();
        e.Handled = true;
    }

    private void LargePreviewFrame_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var pointerPoint = e.GetCurrentPoint(LargePreviewFrame);
        if (!pointerPoint.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isDraggingLargePreview = true;
        _lastLargePreviewPointerPosition = pointerPoint.Position;
        e.Pointer.Capture(LargePreviewFrame);
        e.Handled = true;
    }

    private void LargePreviewFrame_OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isDraggingLargePreview)
        {
            return;
        }

        var pointerPoint = e.GetCurrentPoint(LargePreviewFrame);
        if (!pointerPoint.Properties.IsLeftButtonPressed)
        {
            EndLargePreviewDrag(e.Pointer);
            return;
        }

        var delta = pointerPoint.Position - _lastLargePreviewPointerPosition;
        _largePreviewOffsetX += delta.X;
        _largePreviewOffsetY += delta.Y;
        _lastLargePreviewPointerPosition = pointerPoint.Position;

        UpdateLargePreviewTransform();
        e.Handled = true;
    }

    private void LargePreviewFrame_OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        EndLargePreviewDrag(e.Pointer);
        e.Handled = true;
    }

    private void LargePreviewFrame_OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _isDraggingLargePreview = false;
    }

    private void EndLargePreviewDrag(IPointer pointer)
    {
        _isDraggingLargePreview = false;
        pointer.Capture(null);
    }

    private void ResetLargePreviewViewport()
    {
        _largePreviewScale = MinLargePreviewScale;
        _largePreviewOffsetX = 0;
        _largePreviewOffsetY = 0;
        UpdateLargePreviewTransform();
    }

    private void UpdateLargePreviewTransform()
    {
        LargePreviewImage.RenderTransform = new MatrixTransform(new Matrix(
            _largePreviewScale,
            0,
            0,
            _largePreviewScale,
            _largePreviewOffsetX,
            _largePreviewOffsetY));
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
