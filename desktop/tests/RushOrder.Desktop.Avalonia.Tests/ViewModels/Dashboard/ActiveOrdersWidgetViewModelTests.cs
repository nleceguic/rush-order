using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Dashboard;

public class ActiveOrdersWidgetViewModelTests
{
    [Fact]
    public void NavigateCommand_navigates_to_orders_kanban()
    {
        var nav = new NavigationService();
        var vm = new ActiveOrdersWidgetViewModel(new TestServices().Dashboard(), nav);

        vm.NavigateCommand.Execute(null);

        var placeholder = Assert.IsType<PlaceholderViewModel>(nav.CurrentViewModel);
        Assert.Equal("orders/kanban", placeholder.RouteKey);
    }

    [Fact]
    public async Task Offline_API_shows_Offline_and_no_counts()
    {
        var vm = new ActiveOrdersWidgetViewModel(TestServices.Offline().Dashboard(), new NavigationService());

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Offline, vm.State);
        Assert.Equal(0, vm.Total);
    }

    [Fact]
    public async Task Served_and_paid_orders_are_not_active()
    {
        var vm = new ActiveOrdersWidgetViewModel(
            new TestServices().WithDashboard(pending: 1, inProgress: 3, completed: 4).Dashboard(), new NavigationService());

        await vm.InitializeAsync();

        Assert.Equal(1, vm.Waiting);
        Assert.Equal(3, vm.InProgress);
        Assert.Equal(4, vm.Total);
    }

    [Fact]
    public async Task No_active_orders_shows_Empty()
    {
        var vm = new ActiveOrdersWidgetViewModel(
            new TestServices().WithDashboard(pending: 0, inProgress: 0, completed: 5).Dashboard(), new NavigationService());

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Empty, vm.State);
    }

    [Fact]
    public async Task A_live_order_turns_Empty_into_Ready()
    {
        var vm = new ActiveOrdersWidgetViewModel(
            new TestServices().WithDashboard(pending: 0, inProgress: 0, completed: 0).Dashboard(), new NavigationService());
        await vm.InitializeAsync();

        vm.RegisterNewOrder();

        Assert.Equal(WidgetLoadState.Ready, vm.State);
        Assert.Equal(1, vm.Waiting);
    }

    [Fact]
    public async Task A_live_order_is_ignored_while_the_widget_shows_a_failure()
    {
        var vm = new ActiveOrdersWidgetViewModel(TestServices.Offline().Dashboard(), new NavigationService());
        await vm.InitializeAsync();

        vm.RegisterNewOrder();

        Assert.Equal(WidgetLoadState.Offline, vm.State);
        Assert.Equal(0, vm.Waiting);
    }
}
