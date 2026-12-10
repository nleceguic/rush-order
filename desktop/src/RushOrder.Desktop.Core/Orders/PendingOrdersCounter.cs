using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Hubs;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Core.Orders;

/// <summary>How many orders of the current restaurant are new (pending), for the sidebar badge.
/// Counted by the API on start and again whenever the hub reports an order arriving or changing
/// state, so the figure never drifts from what the Orders screen shows. Lives for one shift:
/// disposing it drops its hub subscriptions.</summary>
public sealed class PendingOrdersCounter : IDisposable
{
    // The badge reads "99+" past this, so there is no need to page through more.
    public const int PageSize = 100;

    private readonly OrdersApiClient _orders;
    private readonly RealtimeService _realtime;
    private readonly SessionState _session;
    private readonly ILogger<PendingOrdersCounter> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _requested;
    private bool _started;
    private bool _disposed;

    /// <summary>The last count, or null until the first one arrives or while the API cannot be read.</summary>
    public int? Count { get; private set; }

    /// <summary>Raised on whichever thread the count arrived; UI subscribers marshal it themselves.</summary>
    public event Action? Changed;

    public PendingOrdersCounter(
        OrdersApiClient orders, RealtimeService realtime, SessionState session, ILogger<PendingOrdersCounter> logger)
    {
        _orders = orders;
        _realtime = realtime;
        _session = session;
        _logger = logger;
    }

    public Task StartAsync()
    {
        if (_started) return Task.CompletedTask;
        _started = true;
        _realtime.OrderReceived += OnOrderReceived;
        _realtime.OrderStatusUpdated += OnOrderStatusUpdated;
        return RefreshAsync();
    }

    /// <summary>Counts again. Calls that arrive while a count is running are folded into one more
    /// count after it, so a burst of hub events costs two requests, not one per event.</summary>
    public async Task RefreshAsync()
    {
        Interlocked.Increment(ref _requested);
        // Checked again after releasing: a call that arrived between the last count and the
        // release found the gate taken and left its request for this loop to pick up.
        while (Volatile.Read(ref _requested) > 0 && !_disposed)
        {
            if (!await _gate.WaitAsync(0)) return;
            try
            {
                while (Interlocked.Exchange(ref _requested, 0) > 0 && !_disposed)
                    await CountOnceAsync();
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    private async Task CountOnceAsync()
    {
        var restaurantId = _session.CurrentRestaurant?.Id;
        if (restaurantId is null) return;

        var result = await _orders.GetOrdersAsync(restaurantId, OrderStatus.Pending, pageSize: PageSize);
        if (_disposed) return;

        int? count = result.IsSuccess ? result.Value!.Count : null;
        if (!result.IsSuccess) _logger.LogInformation("Could not count new orders: {Kind}", result.Error!.Kind);
        if (count == Count) return;

        Count = count;
        Changed?.Invoke();
    }

    private Task OnOrderReceived(OrderReceivedPayload _) => RefreshAsync();

    private Task OnOrderStatusUpdated(string _, string __, DateTimeOffset ___) => RefreshAsync();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _realtime.OrderReceived -= OnOrderReceived;
        _realtime.OrderStatusUpdated -= OnOrderStatusUpdated;
        Changed = null;
    }
}
