using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Configuration;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.Reservations;
using RushOrder.Desktop.Core.ServiceRequests;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Tables;

namespace RushOrder.Desktop.Avalonia.Tests.Support;

/// <summary>Real services over a <see cref="StubApi"/>, without the resilience pipeline, so a
/// failure reaches the caller on the first attempt.</summary>
public sealed class TestServices
{
    /// <summary>A Thursday, at noon UTC.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    public StubApi Api { get; } = new();
    public SessionState Session { get; } = new();
    public ManualTimeProvider Time { get; } = new(Now);
    public NavigationService Navigation { get; } = new();

    public AnalyticsApiClient Analytics() => new(Api.CreateClient(), NullLogger<AnalyticsApiClient>.Instance);

    public RealtimeService Realtime()
    {
        var options = Options.Create(new ApiOptions { ApiBaseUrl = StubApi.BaseAddress });
        return new RealtimeService(Session, new ConnectivityService(Time), options, NullLoggerFactory.Instance);
    }

    /// <summary>A unreachable API: every call fails as if the connection were refused.</summary>
    public static TestServices Offline() => new() { Api = { Unreachable = true } };

    public HomeKpisViewModel Kpis() => new(Analytics(), Session, Time);

    public ActiveOrdersViewModel ActiveOrders() => new(Analytics(), Session, Time, Navigation);

    public ForecastViewModel Forecast() => new(Analytics(), Session);

    public KitchenPaceViewModel Pace() => new(Analytics(), Session, Navigation);

    public ReservationsViewModel Reservations() => new(
        new ReservationsApiClient(Api.CreateClient(), NullLogger<ReservationsApiClient>.Instance),
        new TablesApiClient(Api.CreateClient(), NullLogger<TablesApiClient>.Instance),
        Session, Time, Navigation);

    public AttentionViewModel Attention(ActiveOrdersViewModel orders) => new(
        new ServiceRequestsApiClient(Api.CreateClient(), NullLogger<ServiceRequestsApiClient>.Instance),
        Analytics(), orders, Session, Time, Navigation);

    public HomeViewModel Home(RealtimeService realtime)
    {
        var orders = ActiveOrders();
        var reservations = Reservations();
        var search = new HomeSearchViewModel(orders, reservations,
            new MenuApiClient(Api.CreateClient(), NullLogger<MenuApiClient>.Instance), Session, Navigation);
        return new HomeViewModel(Kpis(), orders, Forecast(), Attention(orders), reservations, Pace(), search,
            realtime, Time, Navigation);
    }

    public TestServices WithSummary(
        decimal salesToday = 1250m, decimal salesLastWeek = 1000m, decimal avgTicket = 31.25m,
        decimal? avgTicketBaseline = 30m, int inKitchen = 2, int ready = 1, int occupied = 5, int tables = 10,
        string service = "Lunch")
    {
        Api.OnData("api/v1/analytics/home/summary", new
        {
            service, currency = "EUR", salesToday, salesLastWeek, avgTicketToday = avgTicket, avgTicketBaseline,
            activeOrders = inKitchen + ready + 1, newOrders = 1, inKitchenOrders = inKitchen, readyOrders = ready,
            servedOrders = 0, tablesOccupied = occupied, tablesTotal = tables,
        });
        return this;
    }

    public static object Order(Guid id, string number, string table, string status, DateTimeOffset placedAt,
        params (string Name, int Quantity)[] items) => new
    {
        id, orderNumber = number, tableName = table, status,
        items = items.Select(i => new { name = i.Name, quantity = i.Quantity }).ToArray(),
        placedAt, isLate = false,
    };

    public TestServices WithActiveOrders(int targetMinutes = 15, params object[] orders)
    {
        Api.OnData("api/v1/analytics/home/active-orders", new { kitchenTargetMinutes = targetMinutes, orders });
        return this;
    }

    public TestServices WithEverythingEmpty()
    {
        WithSummary();
        WithActiveOrders();
        Api.OnData("api/v1/analytics/home/kitchen-pace", new
        {
            averageMinutesToday = (decimal?)null, readyToday = 0, targetMinutes = 15, inKitchenNow = 0, overTargetNow = 0,
        });
        Api.OnData("api/v1/analytics/home/low-stock", Array.Empty<object>());
        Api.OnData("api/v1/analytics/home/forecast", new
        {
            hours = Array.Empty<object>(), hasForecast = false, peakHour = (int?)null, peakPredicted = (decimal?)null,
            topProduct = (object?)null,
        });
        Api.OnData("api/v1/service-requests", Array.Empty<object>());
        Api.OnData("api/v1/reservations", Array.Empty<object>());
        Api.OnData("api/v1/tables", Array.Empty<object>());
        return this;
    }
}
