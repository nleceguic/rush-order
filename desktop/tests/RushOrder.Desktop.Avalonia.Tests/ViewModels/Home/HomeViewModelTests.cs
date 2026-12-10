using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Avalonia.Views.Home;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Home;

public class HomeViewModelTests
{
    private static int Calls(TestServices services, string path) => services.Api.Requests.Count(r => r.Path == path);

    [AvaloniaFact]
    public async Task The_header_shows_the_date_the_service_and_the_time()
    {
        var services = new TestServices().WithEverythingEmpty().WithSummary(service: "Dinner");
        using var home = services.Home(services.Realtime());

        await Eventually.UntilAsync(() => home.Kpis.State == WidgetLoadState.Ready);

        Assert.Equal("Jueves, 10 de diciembre · Turno de cena · 12:00", home.Subtitle);
    }

    [AvaloniaFact]
    public async Task A_new_order_refreshes_the_blocks_it_changes_and_leaves_the_reservations_alone()
    {
        var services = new TestServices().WithEverythingEmpty();
        using var home = services.Home(services.Realtime());
        await Eventually.UntilAsync(() => home.Reservations.State != WidgetLoadState.Loading
                                          && home.Attention.State != WidgetLoadState.Loading);
        var summary = Calls(services, "api/v1/analytics/home/summary");
        var orders = Calls(services, "api/v1/analytics/home/active-orders");
        var reservations = Calls(services, "api/v1/reservations");

        // The payload is not read: the blocks fetch what changed themselves.
        await home.OnOrderReceived(null!);

        Assert.Equal(summary + 1, Calls(services, "api/v1/analytics/home/summary"));
        Assert.Equal(orders + 1, Calls(services, "api/v1/analytics/home/active-orders"));
        Assert.Equal(reservations, Calls(services, "api/v1/reservations"));
    }

    [AvaloniaFact]
    public async Task A_table_call_refreshes_only_needs_attention()
    {
        var services = new TestServices().WithEverythingEmpty();
        using var home = services.Home(services.Realtime());
        await Eventually.UntilAsync(() => home.Attention.State != WidgetLoadState.Loading);
        var summary = Calls(services, "api/v1/analytics/home/summary");
        var requests = Calls(services, "api/v1/service-requests");

        await home.OnServiceRequestChanged(new(Guid.NewGuid(), Guid.Empty, Guid.Empty, "Mesa 3", "CallWaiter",
            "Pending", DateTimeOffset.UtcNow, null, null));

        Assert.Equal(requests + 1, Calls(services, "api/v1/service-requests"));
        Assert.Equal(summary, Calls(services, "api/v1/analytics/home/summary"));
    }

    [AvaloniaFact]
    public async Task A_low_stock_alert_refreshes_only_needs_attention()
    {
        var services = new TestServices().WithEverythingEmpty();
        using var home = services.Home(services.Realtime());
        await Eventually.UntilAsync(() => home.Attention.State != WidgetLoadState.Loading);
        var summary = Calls(services, "api/v1/analytics/home/summary");
        var lowStock = Calls(services, "api/v1/analytics/home/low-stock");

        await home.OnLowStockAlert(Guid.NewGuid().ToString(), "Croquetas", 4);

        Assert.Equal(lowStock + 1, Calls(services, "api/v1/analytics/home/low-stock"));
        Assert.Equal(summary, Calls(services, "api/v1/analytics/home/summary"));
    }

    [AvaloniaFact]
    public async Task New_order_opens_the_orders_screen_on_a_new_order()
    {
        var services = new TestServices().WithEverythingEmpty();
        using var home = services.Home(services.Realtime());

        home.NewOrderCommand.Execute(null);

        Assert.Equal(Routes.Orders, services.Navigation.CurrentRoute);
        Assert.Equal(Routes.NewOrderParameter,
            Assert.IsType<RushOrder.Desktop.Avalonia.Navigation.PlaceholderViewModel>(services.Navigation.CurrentViewModel).Parameter);
        await Task.CompletedTask;
    }

    [AvaloniaFact]
    public async Task A_failing_block_shows_its_own_error_while_the_others_show_their_data()
    {
        var services = new TestServices().WithEverythingEmpty();
        services.Api.On("api/v1/analytics/home/forecast", _ => StubApi.Status(System.Net.HttpStatusCode.InternalServerError));
        using var home = services.Home(services.Realtime());
        var window = new Window { Width = 1440, Height = 960, Content = new HomeView { DataContext = home } };
        window.Show();

        await Eventually.UntilAsync(() => home.Forecast.State == WidgetLoadState.Error
                                          && home.Kpis.State == WidgetLoadState.Ready);
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<HomeView>().Single();
        var forecast = view.FindControl<SectionCard>("ForecastCard")!;
        var retry = forecast.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_Retry");
        Assert.True(retry.IsEffectivelyVisible);
        Assert.Equal("1.250,00 €", view.FindControl<TextBlock>("SalesFigure")!.Text!.Replace(' ', ' '));
        Assert.True(view.FindControl<TextBlock>("SalesFigure")!.IsEffectivelyVisible);
        Assert.Equal(WidgetLoadState.Empty, view.FindControl<SectionCard>("OrdersCard")!.State);
        window.Close();
    }
}
