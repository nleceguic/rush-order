using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Results;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Tables;

namespace RushOrder.Desktop.Core.Offline;

/// <summary>Whether the API has a change or the terminal is keeping it.</summary>
public enum Saved { Sent, Queued }

/// <summary>What the floor and the kitchen work with, with or without the network: reads fall back
/// to the last answer and carry the changes still to be sent; taking orders, moving them on and
/// opening tables are queued when the API cannot be reached.</summary>
public sealed class RestaurantGateway
{
    private const string BoardKey = "board";
    private const string FloorPlanKey = "floor-plan";
    private const string KitchenKey = "kitchen";
    private const string StationsKey = "stations";
    private const string CategoriesKey = "categories";
    private const string ProductsKey = "products";
    private const string DetailsKey = "product-details";

    private readonly OrdersApiClient _orders;
    private readonly TablesApiClient _tables;
    private readonly MenuApiClient _menu;
    private readonly KitchenApiClient _kitchen;
    private readonly OfflineStore _store;
    private readonly ConnectivityService _connectivity;
    private readonly SessionState _session;
    private readonly TimeProvider _time;

    public RestaurantGateway(
        OrdersApiClient orders, TablesApiClient tables, MenuApiClient menu, KitchenApiClient kitchen, OfflineQueue queue,
        OfflineStore store, ConnectivityService connectivity, SessionState session, TimeProvider time)
    {
        _orders = orders;
        _tables = tables;
        _menu = menu;
        _kitchen = kitchen;
        Queue = queue;
        _store = store;
        _connectivity = connectivity;
        _session = session;
        _time = time;
    }

    public OfflineQueue Queue { get; }

    public bool IsOffline => _connectivity.Current.Api == ApiConnectionStatus.Offline;

    /// <summary>The last thing read came from what the terminal keeps: it may be out of date.</summary>
    public bool IsShowingKept { get; private set; }

    private Guid? RestaurantId => _session.CurrentRestaurant?.Id;

    // ── Reading ──────────────────────────────────────────────────────────────

    public async Task<Result<OrderBoardDto>> GetBoardAsync() =>
        (await ReadAsync(BoardKey, () => _orders.GetBoardAsync(RestaurantId)))
        .Map(board => PendingOverlay.On(board, Queue.Pending));

    public async Task<Result<IReadOnlyList<FloorPlanTableDto>>> GetFloorPlanAsync() =>
        (await ReadAsync(FloorPlanKey, () => _tables.GetFloorPlanAsync(RestaurantId)))
        .Map(plan => PendingOverlay.On(plan, Queue.Pending));

    public async Task<Result<KitchenDisplayDto>> GetKitchenAsync(Guid restaurantId) =>
        (await ReadAsync(KitchenKey, () => _kitchen.GetDisplayAsync(restaurantId)))
        .Map(display => PendingOverlay.On(display, Queue.Pending));

    public Task<Result<KitchenSettingsDto>> GetKitchenSettingsAsync(Guid restaurantId) =>
        ReadAsync(StationsKey, () => _kitchen.GetSettingsAsync(restaurantId));

    public Task<Result<IReadOnlyList<CategoryDto>>> GetCategoriesAsync() =>
        ReadAsync(CategoriesKey, () => _menu.GetCategoriesAsync(RestaurantId));

    public Task<Result<IReadOnlyList<ProductSummaryDto>>> GetProductsAsync() =>
        ReadAsync(ProductsKey, () => _menu.GetAllProductsAsync(RestaurantId));

    public async Task<Result<ProductDetailDto>> GetProductAsync(Guid productId)
    {
        if (IsOffline && KeptProduct(productId) is { } kept) return Result<ProductDetailDto>.Ok(kept);
        var result = await _menu.GetProductAsync(productId);
        return result.Error?.Kind == ApiErrorKind.Offline && KeptProduct(productId) is { } last
            ? Result<ProductDetailDto>.Ok(last)
            : result;
    }

    private ProductDetailDto? KeptProduct(Guid productId) =>
        Cached<List<ProductDetailDto>>(DetailsKey)?.FirstOrDefault(p => p.Id == productId);

    /// <summary>Who sits at a table and what they owe. Without the network it is put together from
    /// the floor plan and the board, which know everything but the waiter.</summary>
    public async Task<Result<TableSummaryDto>> GetTableSummaryAsync(Guid tableId)
    {
        if (IsOffline && KeptSummary(tableId) is { } kept) return Result<TableSummaryDto>.Ok(kept);
        var result = await _tables.GetSummaryAsync(tableId);
        return result.Error?.Kind == ApiErrorKind.Offline && KeptSummary(tableId) is { } last
            ? Result<TableSummaryDto>.Ok(last)
            : result;
    }

    private TableSummaryDto? KeptSummary(Guid tableId)
    {
        if (Cached<List<FloorPlanTableDto>>(FloorPlanKey) is not { } plan || Cached<OrderBoardDto>(BoardKey) is not { } board)
            return null;
        if (PendingOverlay.On(plan, Queue.Pending).FirstOrDefault(t => t.Id == tableId) is not { } table) return null;

        var rounds = PendingOverlay.On(board, Queue.Pending).Orders
            .Where(o => o.TableId == tableId && o.Status is not (OrderStatus.Paid or OrderStatus.Cancelled))
            .Select(o => new TableOrderDto(o.Id, o.OrderNumber, o.Status.ToString(), o.Total, o.Currency, o.PlacedAt, o.Items, o.IsPaid))
            .ToList();
        return new TableSummaryDto(
            table.Id, table.Name, table.Capacity, table.Zone, table.Status, table.GuestCount, table.OccupiedSince, null,
            table.BillRequested, rounds, rounds.Where(r => !r.IsPaid).Sum(r => r.Total), rounds.FirstOrDefault()?.Currency ?? "EUR");
    }

    /// <summary>Reads everything a shift may need, so that the network can go at any time.</summary>
    public async Task WarmAsync()
    {
        if (RestaurantId is not { } restaurantId || IsOffline) return;
        await Task.WhenAll(
            GetBoardAsync(), GetFloorPlanAsync(), GetKitchenAsync(restaurantId), GetKitchenSettingsAsync(restaurantId),
            GetCategoriesAsync(), GetProductsAsync(),
            ReadAsync(DetailsKey, () => _menu.GetProductDetailsAsync(restaurantId)));
    }

    private async Task<Result<T>> ReadAsync<T>(string key, Func<Task<Result<T>>> read) where T : class
    {
        // Known to be offline: no need to wait for the request to time out.
        if (IsOffline && Cached<T>(key) is { } kept) return Kept(kept);

        var restaurantId = RestaurantId;
        var result = await read();
        if (result.IsSuccess)
        {
            IsShowingKept = false;
            if (restaurantId is { } id) _store.Cache(id, key, result.Value!);
            return result;
        }
        return result.Error!.Kind == ApiErrorKind.Offline && Cached<T>(key) is { } last ? Kept(last) : result;

        Result<T> Kept(T value)
        {
            IsShowingKept = true;
            return Result<T>.Ok(value);
        }
    }

    private T? Cached<T>(string key) where T : class =>
        RestaurantId is { } restaurantId ? _store.Cached<T>(restaurantId, key) : null;

    // ── Changing ─────────────────────────────────────────────────────────────

    /// <param name="requestId">Sending the same one again never places a second order.</param>
    public async Task<Result<Saved>> PlaceOrderAsync(Guid requestId, PendingOrder order)
    {
        if (!IsOffline)
        {
            var result = await _orders.CreateAsync(
                requestId, order.TableId,
                [.. order.Lines.Select(l => new NewOrderItem(l.ProductId, l.Quantity, l.Notes, l.OptionIds))], order.Notes);
            if (result.Error?.Kind != ApiErrorKind.Offline) return result.Map(_ => Saved.Sent);
        }
        return Queued(PendingKind.PlaceOrder, requestId, order.TableName, requestId, c => c with { Order = order });
    }

    /// <summary>Moves an order on, through every step in between.</summary>
    public async Task<Result<Saved>> ChangeStatusAsync(Guid orderId, string label, OrderStatus from, OrderStatus to)
    {
        // What was done to the order before has to arrive before.
        if (!IsOffline && !Queue.HasChangesTo(orderId))
        {
            ApiError? error = null;
            foreach (var status in OrderSteps.Between(from, to))
            {
                error = (await _orders.UpdateStatusAsync(orderId, status)).Error;
                if (error is not null) break;
            }
            if (error is null) return Result<Saved>.Ok(Saved.Sent);
            if (error.Kind != ApiErrorKind.Offline) return Result<Saved>.Fail(error);
        }
        return Queued(PendingKind.ChangeStatus, Guid.NewGuid(), label, orderId, c => c with { From = from, To = to });
    }

    public async Task<Result<Saved>> OpenTableAsync(Guid tableId, string tableName, int guests)
    {
        if (!IsOffline)
        {
            var result = await _tables.OpenAsync(tableId, guests);
            if (result.Error?.Kind != ApiErrorKind.Offline) return result.Map(_ => Saved.Sent);
        }
        return Queued(PendingKind.OpenTable, Guid.NewGuid(), tableName, tableId, c => c with { Guests = guests });
    }

    private Result<Saved> Queued(
        PendingKind kind, Guid id, string label, Guid targetId, Func<PendingChange, PendingChange> fill)
    {
        if (RestaurantId is not { } restaurantId)
            return Result<Saved>.Fail(new ApiError(ApiErrorKind.Unauthorized, "Nobody is signed in."));
        Queue.Add(fill(new PendingChange(id, restaurantId, kind, targetId, label, _time.GetUtcNow())));
        return Result<Saved>.Ok(Saved.Queued);
    }
}
