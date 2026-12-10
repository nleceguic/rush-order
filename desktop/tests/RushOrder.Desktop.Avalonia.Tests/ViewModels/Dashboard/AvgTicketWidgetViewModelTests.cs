using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Dashboard;

public class AvgTicketWidgetViewModelTests
{
    [Fact]
    public async Task Offline_API_shows_Offline_and_no_figures()
    {
        var vm = new AvgTicketWidgetViewModel(TestServices.Offline().Dashboard());

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Offline, vm.State);
        Assert.Equal(0m, vm.Today);
    }

    [Fact]
    public async Task Shows_the_API_figures()
    {
        var vm = new AvgTicketWidgetViewModel(new TestServices().WithDashboard().Dashboard());

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Ready, vm.State);
        Assert.Equal(31.25m, vm.Today);
        Assert.True(vm.DeltaIsUp);
        Assert.Equal("▲ 25.0% vs. ayer", vm.DeltaText.Replace(',', '.'));
    }

    [Fact]
    public async Task With_no_sales_yesterday_says_so_instead_of_a_percentage()
    {
        var vm = new AvgTicketWidgetViewModel(new TestServices().WithDashboard(revenueYesterday: 0m).Dashboard());

        await vm.InitializeAsync();

        Assert.Equal(WidgetMessages.NoSalesYesterday, vm.DeltaText);
        Assert.Null(vm.DeltaIsUp);
    }
}
