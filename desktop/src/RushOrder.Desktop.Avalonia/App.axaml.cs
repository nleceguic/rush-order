using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RushOrder.Desktop.Avalonia.Attention;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Avalonia.Views.Shell;
#if DEBUG
using RushOrder.Desktop.Avalonia.Views.Catalog;
#endif

namespace RushOrder.Desktop.Avalonia;

public sealed partial class App : Application
{
    private readonly IServiceProvider? _services;

    /// <summary>For the XAML previewer and the headless tests, which load the styles and
    /// resources but never open the main window.</summary>
    public App() { }

    public App(IServiceProvider services) => _services = services;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (_services is not null && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var shell = _services.GetRequiredService<ShellViewModel>();
            desktop.MainWindow = new MainWindow { DataContext = shell };
            _services.GetRequiredService<WindowAttention>().Attach(desktop.MainWindow);
            shell.Start();

            // SIGTERM (logout, kill, a service manager) stops the host but not the UI loop, and
            // the process would never exit; close the UI when the host is asked to stop.
            _services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping
                .Register(() => Dispatcher.UIThread.Post(() => desktop.TryShutdown()));
#if DEBUG
            this.AttachDeveloperTools();
            CatalogShortcut.Attach(desktop.MainWindow);
#endif
        }
        base.OnFrameworkInitializationCompleted();
    }
}
