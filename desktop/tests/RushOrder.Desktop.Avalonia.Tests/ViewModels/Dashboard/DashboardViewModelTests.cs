using Avalonia.Headless.XUnit;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Dashboard;

public class DashboardViewModelTests
{
    // [AvaloniaFact]: the real-time handlers marshal onto the UI dispatcher.
    [AvaloniaFact]
    public async Task TableStatusChanged_patches_only_TablesOccupied_not_other_widgets()
    {
        var services = new TestServices().WithDashboard(tables: 10);
        using var vm = Create(services);
        // The constructor starts a fire-and-forget refresh; settle both widgets before the baseline.
        await vm.Tables.InitializeAsync();
        await vm.Revenue.InitializeAsync();
        await Task.Delay(600, TestContext.Current.CancellationToken);

        var occupiedBefore = vm.Tables.Occupied;
        var revenueBefore = vm.Revenue.RevenueToday;

        await vm.OnTableStatusChanged("table-1", "Occupied");

        Assert.Equal(occupiedBefore + 1, vm.Tables.Occupied);
        Assert.Equal(revenueBefore, vm.Revenue.RevenueToday);
    }

    [AvaloniaFact]
    public async Task Without_the_API_every_widget_shows_Offline()
    {
        using var vm = Create(TestServices.Offline());

        await Task.WhenAll(vm.Revenue.InitializeAsync(), vm.Orders.InitializeAsync(), vm.Tables.InitializeAsync(),
            vm.Ticket.InitializeAsync(), vm.Alerts.InitializeAsync(), vm.Reservations.InitializeAsync());

        WidgetViewModelBase[] widgets = [vm.Revenue, vm.Orders, vm.Tables, vm.Ticket, vm.Alerts, vm.Reservations];
        Assert.All(widgets, w => Assert.Equal(WidgetLoadState.Offline, w.State));
    }

    private static DashboardViewModel Create(TestServices services)
    {
        var data = services.Dashboard();
        var nav = new NavigationService();
        return new DashboardViewModel(
            new RevenueWidgetViewModel(data),
            new ActiveOrdersWidgetViewModel(data, nav),
            new TablesWidgetViewModel(data, nav),
            new AvgTicketWidgetViewModel(data),
            new AlertsWidgetViewModel(data, nav),
            new ReservationsWidgetViewModel(data),
            services.Realtime());
    }
}
