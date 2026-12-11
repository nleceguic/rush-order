using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Storage;
using RushOrder.Desktop.Core.Tables;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Core;

public sealed class OfflineQueueTests : IDisposable
{
    private static readonly Guid Table = Guid.Parse("40000000-0000-0000-0000-000000000004");
    private static readonly Guid Croquetas = Guid.Parse("70000000-0000-0000-0000-000000000001");
    private static readonly Guid Flan = Guid.Parse("70000000-0000-0000-0000-000000000003");

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rushorder-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeFloor _floor = new();
    private readonly SessionState _session = new();
    private ConnectivityService _connectivity = new(TimeProvider.System);
    private OfflineStore _store = null!;
    private OfflineQueue _queue = null!;

    public OfflineQueueTests()
    {
        SignIn(TestServices.RestaurantId);
        Start();
    }

    private RestaurantGateway Gateway => new(Orders(), Tables(), Menu(),
        new KitchenApiClient(_floor.Api.CreateClient(), NullLogger<KitchenApiClient>.Instance),
        _queue, _store, _connectivity, _session, TimeProvider.System);

    private OrdersApiClient Orders() => new(_floor.Api.CreateClient(), NullLogger<OrdersApiClient>.Instance);
    private TablesApiClient Tables() => new(_floor.Api.CreateClient(), NullLogger<TablesApiClient>.Instance);
    private MenuApiClient Menu() => new(_floor.Api.CreateClient(), NullLogger<MenuApiClient>.Instance);

    /// <summary>As opening the app does, over whatever is on disk.</summary>
    private void Start()
    {
        _queue?.Dispose();
        _store?.Dispose();
        _connectivity = new ConnectivityService(TimeProvider.System);
        _store = new OfflineStore(new AppDataPaths(_dir));
        _queue = new OfflineQueue(_store, _connectivity, _session, TimeProvider.System,
            () => new OfflineClients(Orders(), Tables(), Menu()), NullLogger<OfflineQueue>.Instance);
    }

    private void SignIn(Guid restaurantId)
    {
        _session.SignIn(new UserInfo(Guid.NewGuid(), "staff@demo.com", "Staff", "ST", "Waiter"),
            new AuthTokens("access", "refresh", TestServices.Now));
        _session.SetRestaurant(new RestaurantInfo(restaurantId, "El Rincón del Chef", null));
    }

    private void GoOffline()
    {
        _floor.Api.Unreachable = true;
        _connectivity.ReportApiUnreachable();
    }

    private async Task GoOnlineAsync()
    {
        _floor.Api.Unreachable = false;
        _connectivity.ReportApiReachable(synced: false);
        await _queue.SyncAsync();
    }

    private static PendingLine Line(Guid productId, int quantity = 1) =>
        new(Guid.NewGuid(), productId, null, "Croquetas", quantity, 8.5m, [], [], null);

    private static PendingOrder Order(params PendingLine[] lines) =>
        new(Table, "Mesa 4", lines.Length > 0 ? lines : [Line(Croquetas, 2)], "Sin sal");

    private async Task<Guid> PlaceOfflineAsync(params PendingLine[] lines)
    {
        var id = Guid.NewGuid();
        Assert.Equal(Saved.Queued, (await Gateway.PlaceOrderAsync(id, Order(lines))).Value);
        return id;
    }

    // ── Order and duplicates ─────────────────────────────────────────────────

    [Fact]
    public async Task An_order_taken_and_served_offline_arrives_whole_and_in_order()
    {
        GoOffline();
        await Gateway.OpenTableAsync(Table, "Mesa 4", 2);
        var local = await PlaceOfflineAsync();
        await Gateway.ChangeStatusAsync(local, "Mesa 4", OrderStatus.Pending, OrderStatus.Preparing);
        await Gateway.ChangeStatusAsync(local, "Mesa 4", OrderStatus.Preparing, OrderStatus.Ready);
        await Gateway.ChangeStatusAsync(local, "Mesa 4", OrderStatus.Ready, OrderStatus.Served);
        Assert.Equal(5, _queue.Pending.Count);
        Assert.Empty(_floor.Received);

        await GoOnlineAsync();

        Assert.Empty(_queue.Pending);
        Assert.Equal(["open", $"place {local}", "Confirmed", "Preparing", "Ready", "Served"], _floor.Received);
        Assert.Equal("Served", Assert.Single(_floor.Orders).Value.Status);
    }

    [Fact]
    public async Task An_order_whose_answer_was_lost_is_placed_once()
    {
        _floor.LoseNextAnswer = true;
        var id = Guid.NewGuid();

        Assert.Equal(Saved.Queued, (await Gateway.PlaceOrderAsync(id, Order())).Value);
        await _queue.SyncAsync();

        Assert.Empty(_queue.Pending);
        Assert.Single(_floor.Orders);
        Assert.Equal([$"place {id}", $"place {id}"], _floor.Received);
    }

    [Fact]
    public async Task What_is_pending_survives_closing_the_app()
    {
        GoOffline();
        var local = await PlaceOfflineAsync();
        await Gateway.ChangeStatusAsync(local, "Mesa 4", OrderStatus.Pending, OrderStatus.Preparing);

        Start();
        Assert.Equal([PendingKind.PlaceOrder, PendingKind.ChangeStatus], _queue.Pending.Select(c => c.Kind));
        await GoOnlineAsync();

        Assert.Empty(_queue.Pending);
        Assert.Equal("Preparing", Assert.Single(_floor.Orders).Value.Status);
        Assert.Equal("Sin sal", _floor.Orders.Values.Single().Notes);
    }

    [Fact]
    public async Task A_change_waits_for_the_ones_already_queued_for_its_order()
    {
        var order = _floor.Has("Pending");
        GoOffline();
        await Gateway.ChangeStatusAsync(order, "Mesa 4", OrderStatus.Pending, OrderStatus.Preparing);
        _floor.Refusal = () => StubApi.Status(HttpStatusCode.ServiceUnavailable);
        await GoOnlineAsync();

        Assert.Equal(Saved.Queued, (await Gateway.ChangeStatusAsync(order, "Mesa 4", OrderStatus.Preparing, OrderStatus.Ready)).Value);

        _floor.Refusal = null;
        await _queue.SyncAsync();
        Assert.Equal("Ready", _floor.Orders[order].Status);
    }

    [Fact]
    public async Task Another_restaurants_changes_wait_for_someone_of_theirs()
    {
        GoOffline();
        await PlaceOfflineAsync();

        SignIn(Guid.NewGuid());
        await GoOnlineAsync();
        Assert.Empty(_queue.Pending);
        Assert.Empty(_floor.Received);

        SignIn(TestServices.RestaurantId);
        await _queue.SyncAsync();
        Assert.Single(_floor.Orders);
    }

    // ── Retries ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task An_API_error_is_tried_again_and_does_not_hold_up_other_orders()
    {
        var sick = _floor.Has("Preparing");
        var healthy = _floor.Has("Preparing");
        GoOffline();
        await Gateway.ChangeStatusAsync(sick, "Mesa 1", OrderStatus.Preparing, OrderStatus.Ready);
        await Gateway.ChangeStatusAsync(healthy, "Mesa 2", OrderStatus.Preparing, OrderStatus.Ready);
        _floor.Broken.Add(sick);

        await GoOnlineAsync();
        var left = Assert.Single(_queue.Pending);
        Assert.Equal((sick, (PendingConflict?)null), (left.TargetId, left.Conflict));

        _floor.Broken.Clear();
        await _queue.SyncAsync();
        Assert.Empty(_queue.Pending);
    }

    [Fact]
    public async Task Losing_the_network_again_stops_where_it_was()
    {
        GoOffline();
        await PlaceOfflineAsync();
        _connectivity.ReportApiReachable(synced: false); // The probe got through, the orders do not.

        await _queue.SyncAsync();

        Assert.Null(Assert.Single(_queue.Pending).Conflict);
    }

    [Fact]
    public async Task A_shift_without_permission_leaves_the_change_for_another()
    {
        GoOffline();
        await PlaceOfflineAsync();
        _floor.Refusal = () => StubApi.Status(HttpStatusCode.Forbidden);

        await GoOnlineAsync();

        Assert.Null(Assert.Single(_queue.Pending).Conflict);
    }

    // ── Conflicts ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Ready")]
    [InlineData("Served")]
    public async Task An_order_already_there_or_past_it_is_not_asked_about(string status)
    {
        var order = _floor.Has("Preparing");
        GoOffline();
        await Gateway.ChangeStatusAsync(order, "Mesa 4", OrderStatus.Preparing, OrderStatus.Ready);
        _floor.Orders[order].Status = status;

        await GoOnlineAsync();

        Assert.Empty(_queue.Pending);
        Assert.Empty(_floor.Received);
    }

    [Theory]
    [InlineData("Cancelled", ConflictKind.OrderCancelled)]
    [InlineData("Paid", ConflictKind.OrderPaid)]
    public async Task A_closed_order_can_only_be_left_as_it_is(string status, ConflictKind kind)
    {
        var order = _floor.Has("Ready");
        GoOffline();
        await Gateway.ChangeStatusAsync(order, "Mesa 4", OrderStatus.Ready, OrderStatus.Served);
        _floor.Orders[order].Status = status;

        await GoOnlineAsync();
        var conflict = Assert.Single(_queue.Pending);
        Assert.Equal((kind, false), (conflict.Conflict!.Kind, conflict.CanInsist()));

        _queue.Discard(conflict.Id);
        Assert.Empty(_queue.Pending);
        Assert.Equal(status, _floor.Orders[order].Status);
    }

    [Fact]
    public async Task An_order_the_kitchen_took_back_is_asked_about_and_can_be_insisted_on()
    {
        var order = _floor.Has("Ready");
        GoOffline();
        await Gateway.ChangeStatusAsync(order, "Mesa 4", OrderStatus.Ready, OrderStatus.Served);
        _floor.Orders[order].Status = "Preparing";

        await GoOnlineAsync();
        var conflict = Assert.Single(_queue.Pending);
        Assert.Equal((ConflictKind.OrderRecalled, OrderStatus.Preparing), (conflict.Conflict!.Kind, conflict.Conflict.ServerStatus!.Value));

        _queue.Insist(conflict.Id);
        await _queue.SyncAsync();
        Assert.Empty(_queue.Pending);
        Assert.Equal("Served", _floor.Orders[order].Status);
    }

    [Fact]
    public async Task A_conflict_holds_back_only_its_own_order()
    {
        var cancelled = _floor.Has("Preparing");
        var other = _floor.Has("Preparing");
        GoOffline();
        await Gateway.ChangeStatusAsync(cancelled, "Mesa 1", OrderStatus.Preparing, OrderStatus.Ready);
        await Gateway.ChangeStatusAsync(cancelled, "Mesa 1", OrderStatus.Ready, OrderStatus.Served);
        await Gateway.ChangeStatusAsync(other, "Mesa 2", OrderStatus.Preparing, OrderStatus.Ready);
        _floor.Orders[cancelled].Status = "Cancelled";

        await GoOnlineAsync();

        Assert.Equal("Ready", _floor.Orders[other].Status);
        Assert.Equal([true, false], _queue.Pending.Select(c => c.Conflict is not null));
        _queue.Discard(_queue.Pending[0].Id);
        Assert.Empty(_queue.Pending);
    }

    [Fact]
    public async Task The_rest_of_an_order_goes_in_without_the_dish_that_ran_out()
    {
        GoOffline();
        var flan = Line(Flan);
        await PlaceOfflineAsync(Line(Croquetas), flan);
        _floor.SoldOut.Add(Flan);

        await GoOnlineAsync();
        var conflict = Assert.Single(_queue.Pending);
        Assert.Equal(ConflictKind.DishesGone, conflict.Conflict!.Kind);
        Assert.Equal([flan.Id], conflict.Conflict.GoneLines);

        _queue.Insist(conflict.Id);
        await _queue.SyncAsync();
        Assert.Empty(_queue.Pending);
        Assert.Equal([Croquetas], Assert.Single(_floor.Orders).Value.Dishes);
    }

    [Fact]
    public async Task A_table_someone_else_opened_is_not_asked_about()
    {
        GoOffline();
        await Gateway.OpenTableAsync(Table, "Mesa 4", 2);
        _floor.TableTaken = true;

        await GoOnlineAsync();

        Assert.Empty(_queue.Pending);
    }

    // ── What the screens see ─────────────────────────────────────────────────

    [Fact]
    public async Task Offline_the_last_board_is_shown_with_what_was_done_since()
    {
        var order = _floor.Has("Ready");
        await Gateway.GetBoardAsync();
        GoOffline();
        await Gateway.ChangeStatusAsync(order, "Mesa 4", OrderStatus.Ready, OrderStatus.Served);
        var local = await PlaceOfflineAsync();

        var board = (await Gateway.GetBoardAsync()).Value!.Orders;

        Assert.Equal([(order, OrderStatus.Served, true), (local, OrderStatus.Pending, true)],
            board.Select(o => (o.Id, o.Status, o.IsUnsent)));
        Assert.Equal(17m, board[1].Total);
    }

    [Fact]
    public async Task With_nothing_kept_offline_is_an_error()
    {
        GoOffline();

        Assert.False((await Gateway.GetBoardAsync()).IsSuccess);
    }

    public void Dispose()
    {
        _queue.Dispose();
        _store.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    /// <summary>An API with the rules that matter here: it keeps the orders it is sent, once per
    /// request id, and moves them one step at a time.</summary>
    private sealed class FakeFloor
    {
        private static readonly string[] Steps = ["Pending", "Confirmed", "Preparing", "Ready", "Served"];
        private readonly Dictionary<Guid, Guid> _requests = [];

        public StubApi Api { get; } = new();
        public Dictionary<Guid, FakeOrder> Orders { get; } = [];
        public List<string> Received { get; } = [];
        public HashSet<Guid> Broken { get; } = [];
        public HashSet<Guid> SoldOut { get; } = [];
        public bool LoseNextAnswer { get; set; }
        public bool TableTaken { get; set; }
        public Func<HttpResponseMessage>? Refusal { get; set; }

        public FakeFloor()
        {
            Api.OnAsync("api/v1/orders", PlaceAsync);
            Api.On($"api/v1/tables/{Table}/open", _ =>
            {
                Received.Add("open");
                return TableTaken ? Refused("table_not_free") : new HttpResponseMessage(HttpStatusCode.NoContent);
            });
            Api.On("api/v1/menu/products", _ => StubApi.Data(new[]
            {
                MenuHarness.Product(Croquetas, Guid.NewGuid(), "Croquetas", 8.5m),
                MenuHarness.Product(Flan, Guid.NewGuid(), "Flan", 4m, available: !SoldOut.Contains(Flan)),
            }));
            Api.On("api/v1/orders/board", _ => StubApi.Data(new
            {
                kitchenTargetMinutes = 15,
                orders = Orders.Select(o => new
                {
                    id = o.Key, orderNumber = "#2026-0001", tableId = Table, tableName = "Mesa 4", guestCount = 2,
                    status = o.Value.Status, source = "QR", notes = (string?)null, total = 10m, currency = "EUR", isPaid = false,
                    placedAt = TestServices.Now, statusChangedAt = TestServices.Now, items = Array.Empty<object>(),
                }),
            }));
        }

        public Guid Has(string status)
        {
            var id = Guid.NewGuid();
            Add(id, new FakeOrder { Status = status });
            return id;
        }

        private void Add(Guid id, FakeOrder order)
        {
            Orders[id] = order;
            Api.On($"api/v1/orders/{id}", _ => Broken.Contains(id) ? StubApi.Status(HttpStatusCode.InternalServerError) : StubApi.Data(new
            {
                id, orderNumber = "#2026-0001", restaurantId = TestServices.RestaurantId, tableId = Table, tableName = "Mesa 4",
                waiterId = (Guid?)null, waiterName = (string?)null, status = order.Status, source = "Manual", subtotal = 0m,
                taxAmount = 0m, discountAmount = 0m, tipAmount = 0m, total = 0m, currency = "EUR", notes = order.Notes,
                estimatedReadyAt = (DateTimeOffset?)null, cancellationReason = (string?)null, paidAt = (DateTimeOffset?)null,
                createdAt = TestServices.Now, updatedAt = TestServices.Now, items = Array.Empty<object>(),
            }));
            Api.OnAsync($"api/v1/orders/{id}/status", async request =>
            {
                if (Refusal is not null) return Refusal();
                var wanted = (await request.Content!.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString()!;
                if (Array.IndexOf(Steps, wanted) != Array.IndexOf(Steps, order.Status) + 1) return Refused("order.invalid_transition");
                Received.Add(wanted);
                order.Status = wanted;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            });
        }

        private async Task<HttpResponseMessage> PlaceAsync(HttpRequestMessage request)
        {
            if (Refusal is not null) return Refusal();
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>();
            var requestId = body.GetProperty("requestId").GetGuid();
            Received.Add($"place {requestId}");
            var dishes = body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("productId").GetGuid()).ToList();
            if (dishes.Any(SoldOut.Contains)) return StubApi.Problem(HttpStatusCode.UnprocessableEntity, "Product is not available.");

            if (!_requests.TryGetValue(requestId, out var id))
            {
                id = _requests[requestId] = Guid.NewGuid();
                Add(id, new FakeOrder { Status = "Pending", Dishes = dishes, Notes = body.GetProperty("notes").GetString() });
            }
            if (LoseNextAnswer)
            {
                LoseNextAnswer = false;
                throw new HttpRequestException("The connection was reset.");
            }
            return StubApi.Data(new { orderId = id, orderNumber = "#2026-0001" }, HttpStatusCode.Created);
        }

        private static HttpResponseMessage Refused(string code) =>
            StubApi.Problem(HttpStatusCode.UnprocessableEntity, "Refused.", code);
    }

    private sealed class FakeOrder
    {
        public required string Status { get; set; }
        public IReadOnlyList<Guid> Dishes { get; init; } = [];
        public string? Notes { get; init; }
    }
}
