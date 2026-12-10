using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard.AiDashboard;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Dashboard.AiDashboard;

public class KitchenEtaWidgetViewModelTests
{
    [Fact]
    public async Task Offline_API_shows_Offline_and_no_eta()
    {
        var services = TestServices.Offline();
        var vm = new KitchenEtaWidgetViewModel(services.Analytics(), services.Session);

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Offline, vm.State);
        Assert.Equal("—", vm.AverageMinutesText);
    }

    [Fact]
    public async Task Rounds_the_average_half_away_from_zero()
    {
        var services = new TestServices();
        services.Api.OnData("api/v1/analytics/kitchen-eta", new { averageMinutes = 18.5m, sampleSize = 42 });
        var vm = new KitchenEtaWidgetViewModel(services.Analytics(), services.Session);

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Ready, vm.State);
        Assert.Equal("19 min", vm.AverageMinutesText);
        Assert.Equal("últimos 42 pedidos", vm.CaptionText);
    }

    [Fact]
    public async Task No_history_shows_Empty()
    {
        var services = new TestServices();
        services.Api.OnData("api/v1/analytics/kitchen-eta", new { averageMinutes = (decimal?)null, sampleSize = 0 });
        var vm = new KitchenEtaWidgetViewModel(services.Analytics(), services.Session);

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Empty, vm.State);
    }
}
