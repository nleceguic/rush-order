using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Dashboard;

public class TablesWidgetViewModelTests
{
    [Fact]
    public void NavigateCommand_navigates_to_tables_floorplan()
    {
        var nav = new NavigationService();
        var vm = new TablesWidgetViewModel(new TestServices().Dashboard(), nav);

        vm.NavigateCommand.Execute(null);

        var placeholder = Assert.IsType<PlaceholderViewModel>(nav.CurrentViewModel);
        Assert.Equal("tables/floorplan", placeholder.RouteKey);
    }

    [Fact]
    public async Task Offline_API_shows_Offline_and_ignores_live_table_changes()
    {
        var vm = new TablesWidgetViewModel(TestServices.Offline().Dashboard(), new NavigationService());
        await vm.InitializeAsync();

        vm.ApplyTableStatus("Occupied");

        Assert.Equal(WidgetLoadState.Offline, vm.State);
        Assert.Equal(0, vm.Occupied);
    }

    [Fact]
    public async Task No_tables_shows_Empty()
    {
        var vm = new TablesWidgetViewModel(new TestServices().WithDashboard(tables: 0).Dashboard(), new NavigationService());

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Empty, vm.State);
    }
}
