using Avalonia.Headless.XUnit;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Analytics;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Home;

public class HomeBlocksTests
{
    private static readonly DateTimeOffset Now = TestServices.Now;

    // The Spanish culture separates figure and symbol with a no-break space.
    private static string Plain(string text) => text.Replace(' ', ' ').Replace(' ', ' ');

    [Fact]
    public async Task The_indicators_compare_sales_with_the_same_day_last_week_and_the_ticket_with_the_average()
    {
        var services = new TestServices().WithSummary(salesToday: 1250m, salesLastWeek: 1000m, avgTicket: 31.25m,
            avgTicketBaseline: 32.35m, inKitchen: 4, ready: 2, occupied: 17, tables: 25);
        var kpis = services.Kpis();

        await kpis.RefreshAsync();

        Assert.Equal(WidgetLoadState.Ready, kpis.State);
        Assert.Equal("1.250,00 €", Plain(kpis.SalesText));
        Assert.Equal("+25 % frente al jueves pasado", kpis.SalesDetail);
        Assert.Equal(Trend.Up, kpis.SalesTrend);
        Assert.Equal("7", kpis.ActiveText);
        Assert.Equal("4 en cocina · 2 listos para servir", kpis.ActiveDetail);
        Assert.Equal("68 %", kpis.OccupancyText);
        Assert.Equal("17 de 25 mesas", kpis.OccupancyDetail);
        Assert.Equal("−1,10 € frente a la media", Plain(kpis.TicketDetail));
        Assert.Equal(Trend.Down, kpis.TicketTrend);
        Assert.Equal("Lunch", kpis.Service);
    }

    [Fact]
    public async Task Without_anything_to_compare_the_indicators_say_so_instead_of_inventing_a_change()
    {
        var services = new TestServices().WithSummary(salesToday: 0m, salesLastWeek: 0m, avgTicket: 0m,
            avgTicketBaseline: null, tables: 0, occupied: 0);
        var kpis = services.Kpis();

        await kpis.RefreshAsync();

        Assert.Equal("Sin ventas el jueves pasado a esta hora", kpis.SalesDetail);
        Assert.Equal(Trend.Neutral, kpis.SalesTrend);
        Assert.Equal("Sin historial para comparar", kpis.TicketDetail);
        Assert.Equal("—", kpis.OccupancyText);
    }

    [Fact]
    public async Task Every_block_reports_an_unreachable_API_as_offline()
    {
        var services = TestServices.Offline();
        var orders = services.ActiveOrders();
        WidgetViewModelBase[] blocks =
            [services.Kpis(), orders, services.Forecast(), services.Pace(), services.Reservations(), services.Attention(orders)];

        foreach (var block in blocks) await block.RefreshAsync();

        Assert.All(blocks, b => Assert.Equal(WidgetLoadState.Offline, b.State));
    }

    [Theory]
    [InlineData("Pending", StatusKind.New)]
    [InlineData("Confirmed", StatusKind.New)]
    [InlineData("Preparing", StatusKind.Cooking)]
    [InlineData("Ready", StatusKind.Ready)]
    [InlineData("Served", StatusKind.Served)]
    public void An_order_shows_the_same_state_as_on_the_orders_board(string status, StatusKind expected) =>
        Assert.Equal(expected, ActiveOrderRowViewModel.KindOf(status));

    [Fact]
    public async Task An_order_past_the_kitchen_target_is_late_until_it_is_ready()
    {
        Guid late = Guid.NewGuid(), ready = Guid.NewGuid(), fresh = Guid.NewGuid();
        var services = new TestServices().WithActiveOrders(18,
            TestServices.Order(fresh, "#0849", "Mesa 2", "Pending", Now.AddMinutes(-3), ("Gazpacho", 1)),
            TestServices.Order(ready, "#0847", "Mesa 4", "Ready", Now.AddMinutes(-25), ("Croquetas", 2)),
            TestServices.Order(late, "#0846", "Mesa 7", "Preparing", Now.AddMinutes(-21), ("Croquetas", 2), ("Gazpacho", 1)));
        var orders = services.ActiveOrders();

        await orders.RefreshAsync();

        var rows = orders.Rows.ToDictionary(r => r.Id);
        Assert.True(rows[late].IsLate);
        Assert.Equal("21 min", rows[late].ElapsedText);
        Assert.Equal("Croquetas ×2, Gazpacho", rows[late].Dishes);
        Assert.Equal(StatusKind.Cooking, rows[late].StatusKind);
        Assert.False(rows[ready].IsLate);
        Assert.Equal(StatusKind.Ready, rows[ready].StatusKind);
        Assert.False(rows[fresh].IsLate);
        Assert.Equal(StatusKind.New, rows[fresh].StatusKind);

        services.Time.Advance(TimeSpan.FromMinutes(16));
        orders.Tick();

        Assert.True(rows[fresh].IsLate);
        Assert.Equal("19 min", rows[fresh].ElapsedText);
    }

    [Fact]
    public async Task A_refresh_updates_the_rows_in_place_and_shows_at_most_six()
    {
        var first = Guid.NewGuid();
        var services = new TestServices().WithActiveOrders(15,
            TestServices.Order(first, "#0001", "Mesa 1", "Pending", Now, ("Gazpacho", 1)));
        var orders = services.ActiveOrders();
        await orders.RefreshAsync();
        var row = orders.Rows.Single();

        var many = Enumerable.Range(2, 7)
            .Select(i => TestServices.Order(Guid.NewGuid(), $"#000{i}", $"Mesa {i}", "Pending", Now.AddMinutes(i), ("Pan", 1)))
            .Append(TestServices.Order(first, "#0001", "Mesa 1", "Preparing", Now, ("Gazpacho", 1)))
            .ToArray();
        services.WithActiveOrders(15, many);
        await orders.RefreshAsync();

        Assert.Equal(ActiveOrdersViewModel.VisibleRows, orders.Rows.Count);
        Assert.Equal(8, orders.Orders.Count);
        Assert.Equal("2 pedidos más en el tablero", orders.MoreText);
        Assert.DoesNotContain(row, orders.Rows);

        services.WithActiveOrders(15, many.Skip(1).ToArray());
        await orders.RefreshAsync();
        Assert.Equal("1 pedido más en el tablero", orders.MoreText);

        services.WithActiveOrders(15, TestServices.Order(first, "#0001", "Mesa 1", "Ready", Now, ("Gazpacho", 1)));
        await orders.RefreshAsync();
        var again = orders.Rows.Single();
        services.WithActiveOrders(15, TestServices.Order(first, "#0001", "Mesa 1", "Served", Now, ("Gazpacho", 1)));
        await orders.RefreshAsync();

        Assert.Same(again, orders.Rows.Single());
        Assert.Equal(StatusKind.Served, again.StatusKind);
    }

    [Theory]
    [InlineData(0, "0 min")]
    [InlineData(59, "59 min")]
    [InlineData(60, "1 h 00 min")]
    [InlineData(608, "10 h 08 min")]
    public void Long_waits_read_in_hours_and_minutes(int minutes, string expected)
    {
        Assert.Equal(expected, HomeFormat.Minutes(TimeSpan.FromMinutes(minutes)));
    }

    [Fact]
    public async Task No_open_orders_is_an_empty_list_not_an_error()
    {
        var services = new TestServices().WithActiveOrders();
        var orders = services.ActiveOrders();

        await orders.RefreshAsync();

        Assert.Equal(WidgetLoadState.Empty, orders.State);
    }

    [Fact]
    public async Task Needs_attention_lists_table_calls_late_orders_low_stock_and_alerts_with_their_actions()
    {
        Guid request = Guid.NewGuid(), late = Guid.NewGuid(), product = Guid.NewGuid();
        var services = new TestServices().WithActiveOrders(18,
            TestServices.Order(late, "#0846", "Mesa 7", "Preparing", Now.AddMinutes(-21), ("Croquetas", 2)));
        services.Api.OnData("api/v1/service-requests", new[]
        {
            new
            {
                id = request, restaurantId = Guid.Empty, tableId = Guid.NewGuid(), tableName = "Mesa 3",
                type = "RequestBill", status = "Pending", createdAt = Now.AddMinutes(-2),
                acknowledgedAt = (DateTimeOffset?)null, resolvedAt = (DateTimeOffset?)null,
            },
        });
        services.Api.OnData("api/v1/analytics/home/low-stock", new[]
        {
            new { productId = product, name = "Croquetas", remaining = 4, isAvailable = true },
        });
        services.Api.OnData("api/v1/analytics/home/alerts", new[]
        {
            new { type = "long_occupation", message = "Mesa 9 lleva 135 min ocupada", severity = "info" },
        });
        services.Api.OnData($"api/v1/service-requests/{request}/acknowledge", new
        {
            id = request, restaurantId = Guid.Empty, tableId = Guid.NewGuid(), tableName = "Mesa 3",
            type = "RequestBill", status = "Acknowledged", createdAt = Now.AddMinutes(-2),
            acknowledgedAt = Now, resolvedAt = (DateTimeOffset?)null,
        });
        var orders = services.ActiveOrders();
        var attention = services.Attention(orders);

        await orders.RefreshAsync();
        await attention.RefreshAsync();

        Assert.Equal(4, attention.Count);
        Assert.True(attention.HasUnanswered);
        Assert.Equal(["Mesa 3 pide la cuenta", "Pedido #0846 va con retraso", "Croquetas: quedan 4 raciones", "Mesa 9 lleva 135 min ocupada"],
            attention.Items.Select(i => i.Title));
        Assert.Equal("21 min en cocina · objetivo 18", attention.Items[1].Detail);
        Assert.Equal(["Atender", "Ver pedido", "Ver carta", "Ver mesas"], attention.Items.Select(i => i.ActionLabel));

        await attention.Items[0].ActionCommand.ExecuteAsync(null);
        Assert.Contains(services.Api.Requests, r => r.Path == $"api/v1/service-requests/{request}/acknowledge");
        Assert.Null(attention.Items[0].ActionError);

        await attention.Items[2].ActionCommand.ExecuteAsync(null);
        Assert.Equal(Routes.Menu, services.Navigation.CurrentRoute);
        Assert.Equal(product, Assert.IsType<PlaceholderViewModel>(services.Navigation.CurrentViewModel).Parameter);
    }

    [Fact]
    public async Task Needs_attention_fails_as_a_whole_when_one_of_its_sources_fails()
    {
        var services = new TestServices().WithActiveOrders();
        services.Api.OnData("api/v1/service-requests", Array.Empty<object>());
        var orders = services.ActiveOrders();
        var attention = services.Attention(orders);

        await attention.RefreshAsync();

        Assert.Equal(WidgetLoadState.Error, attention.State);
        Assert.Empty(attention.Items);
    }

    [Fact]
    public void The_advice_comes_from_the_forecast_peak_and_its_top_dish()
    {
        var forecast = new HomeForecast([], true, 21, 38.4m,
            new ForecastProductHighlight(Guid.NewGuid(), "Croquetas", 23.2m, 26m));

        var (title, text) = ForecastViewModel.Advice(forecast);

        Assert.Equal("Pico previsto entre las 21:00 y las 22:00", title);
        Assert.Equal(" (unos 38 platos). Croquetas es lo que más se pedirá hoy (unas 23 raciones):" +
                     " conviene tener 26 preparadas antes de las 20:45.", text);
    }

    [Fact]
    public void Without_a_forecast_the_advice_says_why_instead_of_guessing()
    {
        var (title, _) = ForecastViewModel.Advice(new HomeForecast([], false, null, null, null));

        Assert.Equal("Aún no hay previsión para hoy", title);
    }

    [Fact]
    public async Task The_kitchen_pace_is_empty_until_an_order_is_ready_today()
    {
        var services = new TestServices();
        services.Api.OnData("api/v1/analytics/home/kitchen-pace", new
        {
            averageMinutesToday = (decimal?)null, readyToday = 0, targetMinutes = 18, inKitchenNow = 3, overTargetNow = 2,
        });
        var pace = services.Pace();

        await pace.RefreshAsync();

        Assert.Equal(WidgetLoadState.Empty, pace.State);
        Assert.Equal("Objetivo: 18 min · 2 pedidos lo superan ahora mismo", pace.Detail);

        services.Api.OnData("api/v1/analytics/home/kitchen-pace", new
        {
            averageMinutesToday = 14.6m, readyToday = 9, targetMinutes = 18, inKitchenNow = 3, overTargetNow = 0,
        });
        await pace.RefreshAsync();

        Assert.Equal(WidgetLoadState.Ready, pace.State);
        Assert.Equal("15", pace.AverageText);
        Assert.Equal("Objetivo: 18 min · ninguno lo supera ahora mismo", pace.Detail);
    }

    [Fact]
    public async Task Upcoming_reservations_skip_past_and_cancelled_ones_and_name_their_table()
    {
        var table = Guid.NewGuid();
        var services = new TestServices();
        services.Api.OnData("api/v1/tables", new[]
        {
            new
            {
                id = table, restaurantId = Guid.Empty, name = "Mesa 12", capacity = 4, zone = (string?)null,
                qrCode = "", qrUrl = "", status = "Free", positionX = (double?)null, positionY = (double?)null,
                createdAt = Now,
            },
        });
        object Booking(string name, DateTimeOffset at, string status, Guid? tableId = null, string? notes = null, int party = 2) =>
            new { id = Guid.NewGuid(), tableId, guestName = name, partySize = party, reservedAt = at, status, notes };
        services.Api.OnData("api/v1/reservations", new[]
        {
            Booking("Pasada", Now.AddHours(-1), "Confirmed"),
            Booking("Cancelada", Now.AddHours(1), "Cancelled"),
            Booking("García", Now.AddHours(8), "Pending", notes: "Cumpleaños", party: 6),
            Booking("López", Now.AddHours(1), "Confirmed", table),
        });
        var reservations = services.Reservations();

        await reservations.RefreshAsync();

        Assert.Equal(["López", "García"], reservations.Rows.Select(r => r.Name));
        Assert.Equal(new ReservationRow(reservations.Rows[0].Id, "13:00", "López", "2 personas", "Mesa 12"), reservations.Rows[0]);
        Assert.Equal("6 personas · Cumpleaños", reservations.Rows[1].Detail);
        Assert.Equal("Sin mesa", reservations.Rows[1].Table);
    }

    [AvaloniaFact]
    public async Task The_search_finds_orders_tables_and_dishes_and_opens_the_one_chosen()
    {
        var order = Guid.NewGuid();
        var dish = Guid.NewGuid();
        var services = new TestServices().WithEverythingEmpty().WithActiveOrders(15,
            TestServices.Order(order, "#0846", "Mesa 7", "Preparing", Now, ("Croquetas", 2)));
        services.Api.OnData("api/v1/menu/products", new[]
        {
            new
            {
                id = dish, categoryId = Guid.Empty, name = "Puré de patata", description = (string?)null, price = 4.5m,
                currency = "EUR", imageUrl = (string?)null, isAvailable = true, sortOrder = 1, preparationMinutes = 5,
            },
        });
        using var home = services.Home(services.Realtime());
        await Eventually.UntilAsync(() => home.Orders.State == WidgetLoadState.Ready);
        await home.Search.LoadDishesAsync();

        home.Search.Query = "#0846";
        Assert.Equal(["Pedido"], home.Search.Results.Select(r => r.Kind));

        home.Search.Query = "pure";
        var result = Assert.Single(home.Search.Results);
        Assert.Equal("Puré de patata", result.Title);

        home.Search.OpenFirstCommand.Execute(null);

        Assert.Equal(Routes.Menu, services.Navigation.CurrentRoute);
        Assert.Equal(dish, Assert.IsType<PlaceholderViewModel>(services.Navigation.CurrentViewModel).Parameter);
        Assert.Equal("", home.Search.Query);
        Assert.False(home.Search.IsOpen);

        home.Search.Query = "zzz";
        Assert.Equal("Nada coincide con la búsqueda", home.Search.Status);
    }
}
