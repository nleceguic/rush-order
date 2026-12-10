using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Avalonia.Views.Shell;
using RushOrder.Desktop.Core.Connectivity;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Views;

public class MainWindowTests
{
    [AvaloniaFact]
    public void The_sidebar_card_follows_the_connectivity_service()
    {
        var time = new ManualTimeProvider(TestServices.Now);
        var connectivity = new ConnectivityService(time);
        var window = new MainWindow
        {
            DataContext = new MainWindowViewModel(new NavigationService(), new ConnectivityStatusViewModel(connectivity, time)),
        };
        window.Show();

        connectivity.ReportApiReachable(synced: true);
        time.Advance(TimeSpan.FromSeconds(2));
        Dispatcher.UIThread.RunJobs();
        ((MainWindowViewModel)window.DataContext!).Connectivity.Render();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("En línea", window.FindControl<TextBlock>("ConnectivityLabel")!.Text);
        Assert.Equal("Sincronizado hace 2 s", window.FindControl<TextBlock>("ConnectivityDetail")!.Text);

        connectivity.ReportApiUnreachable();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Sin conexión", window.FindControl<TextBlock>("ConnectivityLabel")!.Text);
    }
}
