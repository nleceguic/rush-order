using System.Net;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using RushOrder.Desktop.Core.Dashboard;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Dashboard;

public class AlertsWidgetViewModelTests
{
    [Fact]
    public async Task Offline_API_shows_Offline_and_no_alerts()
    {
        var vm = new AlertsWidgetViewModel(TestServices.Offline().Dashboard(), new NavigationService());

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Offline, vm.State);
        Assert.Empty(vm.Alerts);
        Assert.Equal("No se puede contactar con el servidor.", vm.ErrorMessage);
    }

    [Fact]
    public async Task An_expired_session_shows_Error_with_its_reason()
    {
        var services = new TestServices();
        services.Api.On("api/v1/analytics/dashboard", _ => StubApi.Status(HttpStatusCode.Unauthorized));
        var vm = new AlertsWidgetViewModel(services.Dashboard(), new NavigationService());

        await vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Error, vm.State);
        Assert.Equal("La sesión no es válida. Inicia sesión de nuevo.", vm.ErrorMessage);
    }

    [Fact]
    public async Task Retry_after_the_API_comes_back_shows_the_alerts()
    {
        var services = TestServices.Offline().WithDashboard();
        var vm = new AlertsWidgetViewModel(services.Dashboard(), new NavigationService());
        await vm.InitializeAsync();

        services.Api.Unreachable = false;
        await vm.RetryCommand.ExecuteAsync(null);

        Assert.Equal(WidgetLoadState.Ready, vm.State);
        Assert.Null(vm.ErrorMessage);
        Assert.Equal("Stock bajo: Rioja", Assert.Single(vm.Alerts).Message);
    }

    [Fact]
    public void Prepend_adds_to_the_front_without_a_full_reload()
    {
        var vm = new AlertsWidgetViewModel(new TestServices().Dashboard(), new NavigationService());
        var alert = new AlertDto(Guid.NewGuid(), "Resumen mise en place", AlertSeverity.Info, null, "mise_en_place", DateTimeOffset.Now);

        vm.Prepend(alert);

        Assert.Equal("Resumen mise en place", vm.Alerts[0].Message);
    }

    [Theory]
    [InlineData("Product", "menu/products")]
    [InlineData("Order", "orders/kanban")]
    public void RowClicked_routes_by_ResourceType(string resourceType, string expectedRoute)
    {
        var nav = new NavigationService();
        var vm = new AlertsWidgetViewModel(new TestServices().Dashboard(), nav);
        var alert = new AlertDto(Guid.NewGuid(), "msg", AlertSeverity.Info, null, resourceType, DateTimeOffset.Now);

        vm.RowClickedCommand.Execute(new AlertRowViewModel(alert));

        var placeholder = Assert.IsType<PlaceholderViewModel>(nav.CurrentViewModel);
        Assert.Equal(expectedRoute, placeholder.RouteKey);
    }
}
