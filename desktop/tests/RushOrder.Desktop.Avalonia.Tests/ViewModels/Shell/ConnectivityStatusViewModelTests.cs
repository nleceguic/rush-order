using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Connectivity;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Shell;

public class ConnectivityStatusViewModelTests
{
    private readonly ManualTimeProvider _time = new(TestServices.Now);
    private readonly ConnectivityService _connectivity;
    private readonly TestServices _services = new TestServices().SignedInAs("Waiter");

    public ConnectivityStatusViewModelTests() => _connectivity = new ConnectivityService(_time);

    [AvaloniaFact]
    public void Before_the_first_answer_it_is_checking()
    {
        using var vm = new ConnectivityStatusViewModel(_connectivity, _services.Queue, _time);

        Assert.Equal(ConnectivityIndicator.Checking, vm.Indicator);
        Assert.Equal("Conectando…", vm.Label);
    }

    [AvaloniaFact]
    public void Online_counts_the_seconds_since_the_last_sync()
    {
        using var vm = new ConnectivityStatusViewModel(_connectivity, _services.Queue, _time);
        _connectivity.ReportApiReachable(synced: true);
        _time.Advance(TimeSpan.FromSeconds(12));

        Dispatcher.UIThread.RunJobs();
        vm.Render();

        Assert.Equal(ConnectivityIndicator.Online, vm.Indicator);
        Assert.Equal("En línea", vm.Label);
        Assert.Equal("Sincronizado hace 12 s", vm.Detail);
    }

    [AvaloniaFact]
    public void Offline_says_how_old_the_last_data_is()
    {
        using var vm = new ConnectivityStatusViewModel(_connectivity, _services.Queue, _time);
        _connectivity.ReportApiReachable(synced: true);
        _time.Advance(TimeSpan.FromMinutes(3));
        _connectivity.ReportApiUnreachable();

        Dispatcher.UIThread.RunJobs();

        Assert.Equal(ConnectivityIndicator.Offline, vm.Indicator);
        Assert.Equal("Sin conexión", vm.Label);
        Assert.Equal("Último dato hace 3 min", vm.Detail);
    }

    [AvaloniaFact]
    public void A_reconnecting_hub_is_shown_while_the_API_is_online()
    {
        using var vm = new ConnectivityStatusViewModel(_connectivity, _services.Queue, _time);
        _connectivity.ReportApiReachable(synced: true);
        _connectivity.ReportRealtime(RealtimeConnectionStatus.Reconnecting);

        Dispatcher.UIThread.RunJobs();

        Assert.Equal("En línea", vm.Label);
        Assert.Equal("Reconectando el tiempo real…", vm.Detail);
    }

    [Theory]
    [InlineData(0, "0 s")]
    [InlineData(59, "59 s")]
    [InlineData(60, "1 min")]
    [InlineData(3599, "59 min")]
    [InlineData(7200, "2 h")]
    public void FormatAge_picks_the_unit(int seconds, string expected) =>
        Assert.Equal(expected, ConnectivityStatusViewModel.FormatAge(TimeSpan.FromSeconds(seconds)));
}
