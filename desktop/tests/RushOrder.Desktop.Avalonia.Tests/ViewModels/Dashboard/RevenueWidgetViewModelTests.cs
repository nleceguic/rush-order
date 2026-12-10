using Avalonia.Headless.XUnit;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Dashboard;

public class RevenueWidgetViewModelTests
{
    [Fact]
    public async Task Offline_API_shows_Offline_and_no_revenue()
    {
        var vm = new RevenueWidgetViewModel(TestServices.Offline().Dashboard());

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Offline, vm.State);
        Assert.Equal(0, vm.RevenueToday);
    }

    // [AvaloniaFact]: the counter animation ticks on the UI dispatcher, which only runs inside
    // the headless platform.
    [AvaloniaFact]
    public async Task Counts_up_to_the_API_revenue()
    {
        var vm = new RevenueWidgetViewModel(new TestServices().WithDashboard(revenueToday: 1250m).Dashboard());

        await vm.InitializeAsync();
        await Task.Delay(600, TestContext.Current.CancellationToken);

        Assert.Equal(WidgetLoadState.Ready, vm.State);
        Assert.Equal(1250, vm.RevenueToday, precision: 2);
        Assert.Equal("▲ 25.0% vs. ayer", vm.DeltaText.Replace(',', '.'));
        Assert.True(vm.DeltaIsUp);
    }

    [AvaloniaFact]
    public async Task With_no_sales_yesterday_says_so_instead_of_a_percentage()
    {
        var vm = new RevenueWidgetViewModel(new TestServices().WithDashboard(revenueYesterday: 0m).Dashboard());

        await vm.InitializeAsync();

        Assert.Equal(WidgetMessages.NoSalesYesterday, vm.DeltaText);
        Assert.Null(vm.DeltaIsUp);
    }
}
