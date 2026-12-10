using Avalonia.Threading;
using RushOrder.Desktop.Core.Dashboard;
using RushOrder.Desktop.Core.Hubs;
using RushOrder.Desktop.Core.Realtime;

namespace RushOrder.Desktop.Avalonia.ViewModels.Dashboard;

public sealed class DashboardViewModel : IDisposable
{
    private readonly RealtimeService _realTime;
    private readonly System.Timers.Timer _refreshTimer;

    public RevenueWidgetViewModel Revenue { get; }
    public ActiveOrdersWidgetViewModel Orders { get; }
    public TablesWidgetViewModel Tables { get; }
    public AvgTicketWidgetViewModel Ticket { get; }
    public AlertsWidgetViewModel Alerts { get; }
    public ReservationsWidgetViewModel Reservations { get; }

    public DashboardViewModel(
        RevenueWidgetViewModel revenue, ActiveOrdersWidgetViewModel orders, TablesWidgetViewModel tables,
        AvgTicketWidgetViewModel ticket, AlertsWidgetViewModel alerts, ReservationsWidgetViewModel reservations,
        RealtimeService realTime)
    {
        Revenue = revenue; Orders = orders; Tables = tables;
        Ticket = ticket; Alerts = alerts; Reservations = reservations;
        _realTime = realTime;

        WireRealTime();

        _refreshTimer = new System.Timers.Timer(30_000) { AutoReset = true };
        _refreshTimer.Elapsed += (_, _) => Dispatcher.UIThread.InvokeAsync(RefreshAllAsync);
        _refreshTimer.Start();

        _ = RefreshAllAsync();
    }

    private async Task RefreshAllAsync()
    {
        await Task.WhenAll(
            Revenue.InitializeAsync(), Orders.InitializeAsync(), Tables.InitializeAsync(),
            Ticket.InitializeAsync(), Alerts.InitializeAsync(), Reservations.InitializeAsync());
    }

    // Real-time routing table: each SignalR event maps to exactly one widget, and its handler
    // patches that widget's properties directly; none re-fetches or calls InitializeAsync().
    // Each handler is a named method (not an inline lambda) so Dispose() can unsubscribe it by
    // reference — an anonymous lambda's delegate instance can't be recovered later for -=.
    private void WireRealTime()
    {
        _realTime.OrderReceived += OnOrderReceived;
        _realTime.TableStatusChanged += OnTableStatusChanged;
        _realTime.KitchenAlert += OnKitchenAlert;
        _realTime.MiseEnPlaceAlert += OnMiseEnPlaceAlert;
    }

    private async Task OnOrderReceived(OrderReceivedPayload payload) =>
        await Dispatcher.UIThread.InvokeAsync(Orders.RegisterNewOrder);

    /// <summary>The <see cref="RealtimeService.TableStatusChanged"/> handler. Internal so the unit
    /// test can call it directly: the hub connection is not started in tests.</summary>
    internal async Task OnTableStatusChanged(string tableId, string status) =>
        await Dispatcher.UIThread.InvokeAsync(() => Tables.ApplyTableStatus(status));

    private async Task OnKitchenAlert(string message, string severity) =>
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var alert = new AlertDto(Guid.NewGuid(), message,
                Enum.TryParse<AlertSeverity>(severity, true, out var sev) ? sev : AlertSeverity.Info,
                null, "Order", DateTimeOffset.Now);
            Alerts.Prepend(alert);
        });

    private async Task OnMiseEnPlaceAlert(string message) =>
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var alert = new AlertDto(Guid.NewGuid(), message, AlertSeverity.Info, null, "mise_en_place", DateTimeOffset.Now);
            Alerts.Prepend(alert);
        });

    public void Dispose()
    {
        _realTime.OrderReceived -= OnOrderReceived;
        _realTime.TableStatusChanged -= OnTableStatusChanged;
        _realTime.KitchenAlert -= OnKitchenAlert;
        _realTime.MiseEnPlaceAlert -= OnMiseEnPlaceAlert;
        _refreshTimer.Dispose();
    }
}
