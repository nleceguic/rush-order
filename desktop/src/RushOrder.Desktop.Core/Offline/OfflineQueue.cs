using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Results;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Tables;

namespace RushOrder.Desktop.Core.Offline;

/// <summary>The API clients the queue sends through.</summary>
public sealed record OfflineClients(OrdersApiClient Orders, TablesApiClient Tables, MenuApiClient Menu);

/// <summary>The changes made without the network, kept on disk until the API has them. They go out
/// oldest first. One the API will not take waits for a person to decide, and holds back only the
/// later changes to the same order. Whoever is signed in at the restaurant sends them.</summary>
public sealed class OfflineQueue : IObserver<ConnectivitySnapshot>, IDisposable
{
    public static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan LongestRetry = TimeSpan.FromMinutes(1);
    private const int StepAttempts = 3;

    private enum Outcome { Sent, Conflict, NotAllowed, Retry, Unreachable }

    private readonly OfflineStore _store;
    private readonly ConnectivityService _connectivity;
    private readonly SessionState _session;
    private readonly Func<OfflineClients> _clients;
    private readonly ILogger<OfflineQueue> _logger;
    private readonly ITimer _retryTimer;
    private readonly IDisposable _subscription;
    private readonly Lock _gate = new();
    private readonly List<PendingChange> _changes;
    private Task _run = Task.CompletedTask;
    private bool _running;
    private bool _again;
    private int _failures;
    private ApiConnectionStatus _lastStatus;
    private bool _disposed;

    /// <summary>Raised on whichever thread made the change.</summary>
    public event Action? Changed;

    /// <param name="clients">Called for every round, so a queue that lives as long as the app does
    /// not hold on to old connections.</param>
    public OfflineQueue(
        OfflineStore store, ConnectivityService connectivity, SessionState session, TimeProvider time,
        Func<OfflineClients> clients, ILogger<OfflineQueue> logger)
    {
        _store = store;
        _connectivity = connectivity;
        _session = session;
        _clients = clients;
        _logger = logger;
        _changes = [.. store.LoadChanges()];
        _retryTimer = time.CreateTimer(_ => SyncIfNeeded(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _session.Changed += SyncIfNeeded;
        _subscription = connectivity.Subscribe(this);
    }

    /// <summary>What is waiting at the restaurant of whoever is signed in, oldest first.</summary>
    public IReadOnlyList<PendingChange> Pending
    {
        get { lock (_gate) return [.. _changes.Where(c => c.RestaurantId == _session.CurrentRestaurant?.Id)]; }
    }

    public bool HasChangesTo(Guid orderId)
    {
        lock (_gate) return _changes.Any(c => c.TargetId == orderId);
    }

    public void Add(PendingChange change)
    {
        lock (_gate)
        {
            _store.Add(change);
            _changes.Add(change);
        }
        _logger.LogInformation("Queued {Kind} {Change} for {Target}", change.Kind, change.Id, change.TargetId);
        Changed?.Invoke();
        SyncIfNeeded();
    }

    /// <summary>Does it anyway, without the dishes that are gone if that was the problem.</summary>
    public void Insist(Guid changeId)
    {
        lock (_gate)
        {
            var change = _changes.FirstOrDefault(c => c.Id == changeId);
            if (change?.Conflict is not { } conflict || !change.CanInsist()) return;
            var order = change.Order;
            if (conflict.Kind == ConflictKind.DishesGone)
                order = order! with { Lines = [.. order.Lines.Where(l => !conflict.GoneLines!.Contains(l.Id))] };
            Replace(change with { Order = order, Forced = true, Conflict = null });
        }
        Changed?.Invoke();
        SyncIfNeeded();
    }

    /// <summary>Gives up the change and the later ones to the same order, which build on it.</summary>
    public void Discard(Guid changeId)
    {
        lock (_gate)
        {
            var index = _changes.FindIndex(c => c.Id == changeId);
            if (index < 0) return;
            var target = _changes[index].TargetId;
            var dropped = _changes.Skip(index).Where(c => c.TargetId == target).Select(c => c.Id).ToHashSet();
            _store.Apply(dropped, []);
            _changes.RemoveAll(c => dropped.Contains(c.Id));
        }
        _logger.LogInformation("Discarded change {Change}", changeId);
        Changed?.Invoke();
        SyncIfNeeded();
    }

    // ── Sending ──────────────────────────────────────────────────────────────

    /// <summary>Sends what can be sent. A call while a round runs adds one more round to it.</summary>
    public Task SyncAsync()
    {
        lock (_gate)
        {
            if (_disposed) return Task.CompletedTask;
            _again = true;
            if (!_running)
            {
                _running = true;
                _run = Task.Run(RunAsync);
            }
            return _run;
        }
    }

    private void SyncIfNeeded()
    {
        if (CanSend && Pending.Any(c => c.Conflict is null)) _ = SyncAsync();
    }

    private bool CanSend =>
        _session is { IsAuthenticated: true, CurrentRestaurant: not null }
        && _connectivity.Current.Api != ApiConnectionStatus.Offline;

    private async Task RunAsync()
    {
        while (true)
        {
            lock (_gate)
            {
                if (!_again || _disposed)
                {
                    _running = false;
                    return;
                }
                _again = false;
            }

            var retry = true;
            try
            {
                retry = await RoundAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "A round of pending changes failed");
            }
            ScheduleRetry(retry);
        }
    }

    private void ScheduleRetry(bool retry)
    {
        if (!retry)
        {
            _failures = 0;
            _retryTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }
        var delay = FirstRetry * Math.Pow(2, Math.Min(_failures++, 6));
        _retryTimer.Change(delay < LongestRetry ? delay : LongestRetry, Timeout.InfiniteTimeSpan);
    }

    /// <returns>Whether something is worth trying again later.</returns>
    private async Task<bool> RoundAsync()
    {
        var clients = _clients();
        var held = new HashSet<Guid>();
        var retry = false;
        while (CanSend && Next(held) is { } change)
        {
            switch (await SendAsync(clients, change))
            {
                case Outcome.Sent:
                    _failures = 0;
                    break;
                case Outcome.Unreachable:
                    return true;
                case Outcome.Retry:
                    retry = true;
                    held.Add(change.TargetId);
                    break;
                default:
                    held.Add(change.TargetId);
                    break;
            }
        }
        return retry;
    }

    private PendingChange? Next(HashSet<Guid> held)
    {
        foreach (var change in Pending)
        {
            if (change.Conflict is not null) held.Add(change.TargetId);
            else if (!held.Contains(change.TargetId)) return change;
        }
        return null;
    }

    private Task<Outcome> SendAsync(OfflineClients clients, PendingChange change) => change.Kind switch
    {
        PendingKind.OpenTable => OpenTableAsync(clients, change),
        PendingKind.PlaceOrder => PlaceOrderAsync(clients, change),
        _ => ChangeStatusAsync(clients, change),
    };

    private async Task<Outcome> OpenTableAsync(OfflineClients clients, PendingChange change)
    {
        var result = await clients.Tables.OpenAsync(change.TargetId, change.Guests!.Value);
        // Someone seated the guests first, which is what was wanted.
        if (result.Error is not { } error || error.Code == "table_not_free") return Done(change);
        return Failed(change, error);
    }

    private async Task<Outcome> PlaceOrderAsync(OfflineClients clients, PendingChange change)
    {
        var order = change.Order!;
        var result = await clients.Orders.CreateAsync(
            change.Id, order.TableId, [.. order.Lines.Select(l => new NewOrderItem(l.ProductId, l.Quantity, l.Notes, l.OptionIds))],
            order.Notes);
        if (result.Error is not { } error) return Placed(change, result.Value!.OrderId);
        if (OutcomeOf(error) != Outcome.Conflict) return Failed(change, error);

        // The refusal does not say which dish it was about.
        var menu = await clients.Menu.GetAllProductsAsync(change.RestaurantId);
        if (menu.Error is { } menuError && OutcomeOf(menuError) != Outcome.Conflict) return Failed(change, menuError);
        var gone = menu.Value is { } products ? GoneLines(order, products) : [];
        return gone.Count > 0 ? Conflicts(change, new PendingConflict(ConflictKind.DishesGone, GoneLines: gone)) : Failed(change, error);
    }

    private static List<Guid> GoneLines(PendingOrder order, IReadOnlyList<ProductSummaryDto> menu)
    {
        var products = menu.ToDictionary(p => p.Id);
        return
        [
            .. order.Lines.GroupBy(l => l.ProductId)
                .Where(lines => !products.TryGetValue(lines.Key, out var product) || !product.IsAvailable
                                || (product.StockTracking && product.StockQuantity < lines.Sum(l => l.Quantity)))
                .SelectMany(lines => lines).Select(l => l.Id),
        ];
    }

    private async Task<Outcome> ChangeStatusAsync(OfflineClients clients, PendingChange change)
    {
        ApiError? refusal = null;
        for (var attempt = 0; attempt < StepAttempts; attempt++)
        {
            var read = await clients.Orders.GetOrderAsync(change.TargetId);
            if (read.Error is { } readError) return Failed(change, readError);

            var order = read.Value!;
            if (order.Status == OrderStatus.Cancelled)
                return Conflicts(change, new PendingConflict(ConflictKind.OrderCancelled, order.Status, order.CancellationReason));
            if (order.Status == OrderStatus.Paid)
                return Conflicts(change, new PendingConflict(ConflictKind.OrderPaid, order.Status));
            if (order.Status >= change.To) return Done(change);
            if (order.Status < change.From && !change.Forced)
                return Conflicts(change, new PendingConflict(ConflictKind.OrderRecalled, order.Status));

            refusal = null;
            foreach (var status in OrderSteps.Between(order.Status, change.To))
            {
                refusal = (await clients.Orders.UpdateStatusAsync(change.TargetId, status)).Error;
                if (refusal is not null) break;
            }
            if (refusal is null) return Done(change);
            // Someone moved it between reading it and changing it: look again.
            if (refusal.Code != "order.invalid_transition") break;
        }
        return Failed(change, refusal!);
    }

    private static Outcome OutcomeOf(ApiError error) => error switch
    {
        { Kind: ApiErrorKind.Offline } => Outcome.Unreachable,
        { Kind: ApiErrorKind.Unauthorized or ApiErrorKind.Forbidden } => Outcome.NotAllowed,
        { Kind: ApiErrorKind.InvalidResponse } or { StatusCode: null or 408 or 429 or >= 500 } => Outcome.Retry,
        _ => Outcome.Conflict,
    };

    private Outcome Failed(PendingChange change, ApiError error)
    {
        var outcome = OutcomeOf(error);
        return outcome == Outcome.Conflict
            ? Conflicts(change, new PendingConflict(ConflictKind.Refused, Code: error.Code, StatusCode: error.StatusCode))
            : outcome;
    }

    private Outcome Conflicts(PendingChange change, PendingConflict conflict)
    {
        _logger.LogWarning("{Kind} {Change} conflicts: {Conflict}", change.Kind, change.Id, conflict.Kind);
        lock (_gate) Replace(change with { Conflict = conflict });
        Changed?.Invoke();
        return Outcome.Conflict;
    }

    private Outcome Done(PendingChange change)
    {
        lock (_gate)
        {
            _store.Apply([change.Id], []);
            _changes.RemoveAll(c => c.Id == change.Id);
        }
        _logger.LogInformation("Sent {Kind} {Change}", change.Kind, change.Id);
        Changed?.Invoke();
        return Outcome.Sent;
    }

    /// <summary>The order has an id of the API's now; what was done to it meanwhile follows it there.</summary>
    private Outcome Placed(PendingChange change, Guid orderId)
    {
        lock (_gate)
        {
            var later = _changes.Where(c => c.TargetId == change.TargetId && c.Id != change.Id)
                .Select(c => c with { TargetId = orderId }).ToList();
            _store.Apply([change.Id], later);
            _changes.RemoveAll(c => c.Id == change.Id);
            foreach (var moved in later) _changes[_changes.FindIndex(c => c.Id == moved.Id)] = moved;
        }
        _logger.LogInformation("Placed {Change} as order {Order}", change.Id, orderId);
        Changed?.Invoke();
        return Outcome.Sent;
    }

    private void Replace(PendingChange change)
    {
        var index = _changes.FindIndex(c => c.Id == change.Id);
        if (index < 0) return;
        _store.Apply([], [change]);
        _changes[index] = change;
    }

    // ── When to try ──────────────────────────────────────────────────────────

    void IObserver<ConnectivitySnapshot>.OnNext(ConnectivitySnapshot value)
    {
        var before = _lastStatus;
        _lastStatus = value.Api;
        if (value.Api == ApiConnectionStatus.Online && before != ApiConnectionStatus.Online) SyncIfNeeded();
    }

    void IObserver<ConnectivitySnapshot>.OnError(Exception error) { }

    void IObserver<ConnectivitySnapshot>.OnCompleted() { }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _subscription.Dispose();
        _session.Changed -= SyncIfNeeded;
        _retryTimer.Dispose();
    }
}
