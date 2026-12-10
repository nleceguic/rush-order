using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard.AiDashboard;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Dashboard.AiDashboard;

public class SuggestionOfTheDayWidgetViewModelTests
{
    [Fact]
    public async Task Offline_API_shows_Offline_and_no_product()
    {
        var services = TestServices.Offline();
        var vm = new SuggestionOfTheDayWidgetViewModel(services.Analytics(), services.Session, services.Time);

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Offline, vm.State);
        Assert.Null(vm.ProductName);
    }

    [Fact]
    public async Task Shows_the_top_forecast_product_for_today()
    {
        var services = new TestServices();
        services.Api.OnData("api/v1/analytics/demand-forecast", new
        {
            summary = new
            {
                totalCovers = 86m, peakHour = 21,
                topProducts = new[] { new { productId = Guid.NewGuid(), name = "Paella valenciana", predictedQuantity = 24m } },
            },
            hourly = new[] { new { hour = 21, predictedOrders = 14m, predictedRevenue = 224m }, new { hour = 13, predictedOrders = 9m, predictedRevenue = 148m } },
            products = Array.Empty<object>(),
        });
        var vm = new SuggestionOfTheDayWidgetViewModel(services.Analytics(), services.Session, services.Time);

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Ready, vm.State);
        Assert.Equal("Paella valenciana", vm.ProductName);
        Assert.Contains("date=2026-12-10", services.Api.Requests.Single().Query);
    }
}
