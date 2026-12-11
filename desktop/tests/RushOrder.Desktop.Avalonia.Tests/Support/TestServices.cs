using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Photos;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Avalonia.ViewModels.Menu;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Avalonia.ViewModels.Tables;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Configuration;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Payments;
using RushOrder.Desktop.Core.Printing;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.Reservations;
using RushOrder.Desktop.Core.ServiceRequests;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Storage;
using RushOrder.Desktop.Core.Tables;
using RushOrder.Desktop.Core.Terminals;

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
    public RecordedSound Sound { get; } = new();

    public TerminalPreferencesStore Preferences => _preferences ??= new(Paths, NullLogger<TerminalPreferencesStore>.Instance);

    private TerminalPreferencesStore? _preferences;

    /// <summary>A folder of its own, created on first use.</summary>
    public AppDataPaths Paths => _paths ??= new(Path.Combine(Path.GetTempPath(), "rushorder-tests", Guid.NewGuid().ToString("N")));

    private AppDataPaths? _paths;

    public ConnectivityService Connectivity => _connectivity ??= new(Time);

    private ConnectivityService? _connectivity;

    public OfflineStore OfflineStore => _offlineStore ??= new(Paths);

    private OfflineStore? _offlineStore;

    public OfflineQueue Queue => _queue ??= new(
        OfflineStore, Connectivity, Session, Time,
        () => new OfflineClients(OrdersClient(), TablesClient(), MenuClient()), NullLogger<OfflineQueue>.Instance);

    private OfflineQueue? _queue;

    public RecordedPrinter PrintedPaper { get; } = new();
    public RecordedOpener Opened { get; } = new();

    public OrdersApiClient OrdersClient() => new(Api.CreateClient(), NullLogger<OrdersApiClient>.Instance);

    public TablesApiClient TablesClient() => new(Api.CreateClient(), NullLogger<TablesApiClient>.Instance);

    public MenuApiClient MenuClient() => new(Api.CreateClient(), NullLogger<MenuApiClient>.Instance);

    public KitchenApiClient KitchenClient() => new(Api.CreateClient(), NullLogger<KitchenApiClient>.Instance);

    public RestaurantGateway Gateway() => new(
        OrdersClient(), TablesClient(), MenuClient(), KitchenClient(), Queue, OfflineStore, Connectivity, Session, Time);

    public TicketPrinter Printer(TerminalPreferencesStore? preferences = null) => new(
        PrintedPaper, preferences ?? Preferences, Gateway(),
        new PaymentsApiClient(Api.CreateClient(), NullLogger<PaymentsApiClient>.Instance), Session, Paths, Opened, Time,
        NullLogger<TicketPrinter>.Instance);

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

    public static readonly Guid RestaurantId = Guid.Parse("7e57a000-0000-0000-0000-000000000001");

    public TablesViewModel Tables(RealtimeService realtime) => new(
        TablesClient(), Gateway(),
        new ReservationsApiClient(Api.CreateClient(), NullLogger<ReservationsApiClient>.Instance),
        Session, realtime, Time, Navigation);

    public OrdersViewModel Orders() => new(
        OrdersClient(), TablesClient(), Gateway(), Printer(), Session, Realtime(), Time, Navigation, Preferences, Sound);

    public MenuViewModel Menu() => new(
        new MenuApiClient(Api.CreateClient(), NullLogger<MenuApiClient>.Instance),
        new PhotoLoader(Api.CreateClient(), NullLogger<PhotoLoader>.Instance),
        Session, Realtime(), Time, Navigation);

    /// <summary>A staff member of the given role, on the test restaurant.</summary>
    public TestServices SignedInAs(string role)
    {
        Session.SignIn(new UserInfo(Guid.NewGuid(), "staff@demo.com", "Staff", "ST", role),
            new AuthTokens("access", "refresh", Now.AddHours(1)));
        Session.SetRestaurant(new RestaurantInfo(RestaurantId, "El Rincón del Chef", null));
        return this;
    }

    public static object FloorTable(
        Guid id, string name, string status = "Free", string zone = "Salón", double x = 0, double y = 0,
        int capacity = 4, bool billRequested = false, int? guests = null, DateTimeOffset? occupiedSince = null,
        DateTimeOffset? nextReservationAt = null, string shape = "Square", double width = 96, double height = 96) => new
    {
        id, name, capacity, zone, status, positionX = x, positionY = y,
        activeOrderCount = 0, currentOrderNumber = (string?)null,
        shape, width, height, guestCount = guests, occupiedSince, billRequested, nextReservationAt,
    };

    public TestServices WithReservations(params object[] reservations)
    {
        Api.OnData("api/v1/reservations", reservations);
        return this;
    }

    public TestServices WithFloorPlan(params object[] tables)
    {
        Api.OnData("api/v1/tables/floorplan", tables);
        return this;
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
        Api.OnData("api/v1/analytics/home/alerts", Array.Empty<object>());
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

/// <summary>What was sent to the printers, or a printer that does not answer.</summary>
public sealed class RecordedPrinter : IPrinterTransport
{
    public List<(PrinterConfig Printer, byte[] Data)> Sent { get; } = [];
    public bool IsOff { get; set; }

    public Task SendAsync(PrinterConfig printer, byte[] data, CancellationToken ct)
    {
        if (IsOff) throw new IOException("The printer is off.");
        Sent.Add((printer, data));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(["EPSON TM-T20"]);
}

public sealed class RecordedOpener : IDocumentOpener
{
    public List<string> Paths { get; } = [];
    public void Open(string path) => Paths.Add(path);
}
