using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Core.Configuration;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Hubs;
using RushOrder.Desktop.Core.ServiceRequests;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Core.Realtime;

/// <summary>Keeps one connection to the restaurant hub while someone is signed in with a
/// restaurant selected, and republishes its events. A first connection that fails is retried
/// when the API is seen online again; after that SignalR's own reconnection takes over.</summary>
public sealed class RealtimeService : IHostedService, IObserver<ConnectivitySnapshot>, IAsyncDisposable
{
    private readonly SessionState _session;
    private readonly ConnectivityService _connectivity;
    private readonly ApiOptions _options;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<RealtimeService> _logger;
    private readonly SemaphoreSlim _sync = new(1, 1);

    private RestaurantHubClient? _client;
    private Guid? _joinedRestaurantId;
    private IDisposable? _connectivitySubscription;

    public event Func<OrderReceivedPayload, Task>? OrderReceived;
    public event Func<string, string, DateTimeOffset, Task>? OrderStatusUpdated;
    public event Func<string, Task>? OrderItemsChanged;
    public event Func<string, string, Task>? TableStatusChanged;
    public event Func<string, string, Task>? KitchenAlert;
    public event Func<string, Task>? MiseEnPlaceAlert;
    public event Func<string, bool, Task>? ProductAvailabilityChanged;
    public event Func<string, Task>? MenuChanged;
    public event Func<string, string, int, Task>? LowStockAlert;
    public event Func<ServiceRequestDto, Task>? ServiceRequestCreated;
    public event Func<ServiceRequestDto, Task>? ServiceRequestUpdated;

    public RealtimeService(
        SessionState session, ConnectivityService connectivity, IOptions<ApiOptions> options, ILoggerFactory loggerFactory)
    {
        _session = session;
        _connectivity = connectivity;
        _options = options.Value;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<RealtimeService>();
    }

    public Task StartAsync(CancellationToken ct)
    {
        _session.Changed += OnSessionChanged;
        _connectivitySubscription = _connectivity.Subscribe(this);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken ct)
    {
        _session.Changed -= OnSessionChanged;
        _connectivitySubscription?.Dispose();
        await _sync.WaitAsync(ct);
        try { await DisconnectAsync(); }
        finally { _sync.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null) await _client.DisposeAsync();
        _sync.Dispose();
    }

    private void OnSessionChanged() => _ = SyncConnectionAsync();

    void IObserver<ConnectivitySnapshot>.OnNext(ConnectivitySnapshot value)
    {
        if (value.Api == ApiConnectionStatus.Online && _client is null) _ = SyncConnectionAsync();
    }

    void IObserver<ConnectivitySnapshot>.OnError(Exception error) { }
    void IObserver<ConnectivitySnapshot>.OnCompleted() { }

    private async Task SyncConnectionAsync()
    {
        await _sync.WaitAsync();
        try
        {
            var restaurantId = _session.IsAuthenticated ? _session.CurrentRestaurant?.Id : null;
            if (restaurantId == _joinedRestaurantId && (_client is not null || restaurantId is null)) return;

            await DisconnectAsync();
            if (restaurantId is { } id) await ConnectAsync(id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not update the restaurant hub connection");
        }
        finally
        {
            _sync.Release();
        }
    }

    private async Task ConnectAsync(Guid restaurantId)
    {
        var client = new RestaurantHubClient(
            _options.RestaurantHubUrl.AbsoluteUri,
            () => Task.FromResult(_session.Tokens?.AccessToken),
            _loggerFactory.CreateLogger<RestaurantHubClient>());
        Wire(client);

        _connectivity.ReportRealtime(RealtimeConnectionStatus.Connecting);
        try
        {
            await client.StartAsync();
            await client.JoinRestaurantAsync(restaurantId.ToString());
            _client = client;
            _joinedRestaurantId = restaurantId;
            _connectivity.ReportRealtime(RealtimeConnectionStatus.Connected);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Could not connect to the restaurant hub: {Reason}", ex.Message);
            await client.DisposeAsync();
            _connectivity.ReportRealtime(RealtimeConnectionStatus.Disconnected);
        }
    }

    private async Task DisconnectAsync()
    {
        if (_client is null) return;
        await _client.DisposeAsync();
        _client = null;
        _joinedRestaurantId = null;
        _connectivity.ReportRealtime(RealtimeConnectionStatus.Disconnected);
    }

    private void Wire(RestaurantHubClient client)
    {
        client.OnOrderReceived += p => OrderReceived?.Invoke(p) ?? Task.CompletedTask;
        client.OnOrderStatusUpdated += (id, status, at) => OrderStatusUpdated?.Invoke(id, status, at) ?? Task.CompletedTask;
        client.OnOrderItemsChanged += id => OrderItemsChanged?.Invoke(id) ?? Task.CompletedTask;
        client.OnTableStatusChanged += (id, status) => TableStatusChanged?.Invoke(id, status) ?? Task.CompletedTask;
        client.OnKitchenAlert += (message, severity) => KitchenAlert?.Invoke(message, severity) ?? Task.CompletedTask;
        client.OnMiseEnPlaceAlert += message => MiseEnPlaceAlert?.Invoke(message) ?? Task.CompletedTask;
        client.OnProductAvailabilityChanged += (id, available) =>
            ProductAvailabilityChanged?.Invoke(id, available) ?? Task.CompletedTask;
        client.OnMenuChanged += id => MenuChanged?.Invoke(id) ?? Task.CompletedTask;
        client.OnLowStockAlert += (id, name, remaining) => LowStockAlert?.Invoke(id, name, remaining) ?? Task.CompletedTask;
        client.OnServiceRequestCreated += request => ServiceRequestCreated?.Invoke(request) ?? Task.CompletedTask;
        client.OnServiceRequestUpdated += request => ServiceRequestUpdated?.Invoke(request) ?? Task.CompletedTask;
        client.StateChanged += state => _connectivity.ReportRealtime(state switch
        {
            HubConnectionState.Connected => RealtimeConnectionStatus.Connected,
            HubConnectionState.Reconnecting => RealtimeConnectionStatus.Reconnecting,
            HubConnectionState.Connecting => RealtimeConnectionStatus.Connecting,
            _ => RealtimeConnectionStatus.Disconnected,
        });
    }
}
