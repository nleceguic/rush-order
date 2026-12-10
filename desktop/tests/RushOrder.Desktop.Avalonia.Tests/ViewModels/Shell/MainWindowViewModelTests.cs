using Avalonia.Headless.XUnit;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Connectivity;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Shell;

// [AvaloniaFact]: the connectivity card owns a UI-dispatcher timer.
public class MainWindowViewModelTests
{
    [AvaloniaFact]
    public void SelectNav_navigates_to_the_item_route_and_updates_ActiveRouteKey()
    {
        var vm = Create();
        var dashboardItem = vm.NavItems.Single(i => i.RouteKey == "dashboard");

        vm.SelectNavCommand.Execute(dashboardItem);

        Assert.Equal("dashboard", vm.ActiveRouteKey);
        Assert.IsType<PlaceholderViewModel>(vm.CurrentContent);
    }

    [AvaloniaFact]
    public void NavItems_contains_all_10_sidebar_entries_matching_WinForms_MainForm()
    {
        var vm = Create();

        Assert.Equal(10, vm.NavItems.Count);
        Assert.Contains(vm.NavItems, i => i.RouteKey == "dashboard");
        Assert.Contains(vm.NavItems, i => i.RouteKey == "panel-ia");
    }

    private static MainWindowViewModel Create()
    {
        var time = new ManualTimeProvider(TestServices.Now);
        return new MainWindowViewModel(new NavigationService(),
            new ConnectivityStatusViewModel(new ConnectivityService(time), time));
    }
}
