using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ImageBucketLite.Views;

namespace ImageBucketLite;

public partial class App : Application
{
    private AppBootstrapper? _bootstrapper;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        _bootstrapper = new AppBootstrapper();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = _bootstrapper.CreateMainWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
