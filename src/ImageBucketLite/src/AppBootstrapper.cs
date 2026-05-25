using ImageBucketLite.Services;
using ImageBucketLite.ViewModels;
using ImageBucketLite.Views;

namespace ImageBucketLite;

internal sealed class AppBootstrapper
{
    private readonly IAppSettingsStore _settingsStore = new JsonAppSettingsStore();

    public MainWindow CreateMainWindow()
    {
        return new MainWindow
        {
            DataContext = new MainWindowViewModel(_settingsStore)
        };
    }
}
