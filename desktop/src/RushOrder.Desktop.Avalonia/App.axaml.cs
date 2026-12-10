using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard.AiDashboard;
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
            var nav = _services.GetRequiredService<INavigationService>();
            // AlertsWidgetViewModel is transient, so the Dashboard and the Panel IA each own an
            // instance with its own load state.
            nav.Register("dashboard", _ => _services.GetRequiredService<DashboardViewModel>());
            nav.Register("panel-ia", _ => _services.GetRequiredService<AiDashboardViewModel>());

            desktop.MainWindow = new MainWindow { DataContext = _services.GetRequiredService<MainWindowViewModel>() };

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
