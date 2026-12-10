using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Dashboard;

public class ReservationsWidgetViewModelTests
{
    [Fact]
    public async Task Offline_API_shows_Offline_and_no_reservations()
    {
        var vm = new ReservationsWidgetViewModel(TestServices.Offline().Dashboard());

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Offline, vm.State);
        Assert.Empty(vm.Reservations);
    }

    [Fact]
    public async Task No_upcoming_reservations_shows_Empty()
    {
        var services = new TestServices();
        services.Api.OnData("api/v1/reservations", Array.Empty<object>());
        var vm = new ReservationsWidgetViewModel(services.Dashboard());

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Empty, vm.State);
    }
}
