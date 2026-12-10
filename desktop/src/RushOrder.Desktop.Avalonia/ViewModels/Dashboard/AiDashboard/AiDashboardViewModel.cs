using Avalonia.Threading;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using RushOrder.Desktop.Core.Dashboard;
using RushOrder.Desktop.Core.Realtime;

namespace RushOrder.Desktop.Avalonia.ViewModels.Dashboard.AiDashboard;

public sealed class AiDashboardViewModel : IDisposable
{
    private readonly RealtimeService _realTime;
    private readonly System.Timers.Timer _refreshTimer;

    public TodayForecastWidgetViewModel Forecast { get; }
    public SuggestionOfTheDayWidgetViewModel Suggestion { get; }
    public AlertsWidgetViewModel Alerts { get; }
    public KitchenEtaWidgetViewModel Eta { get; }

    public AiDashboardViewModel(
        TodayForecastWidgetViewModel forecast, SuggestionOfTheDayWidgetViewModel suggestion,
        AlertsWidgetViewModel alerts, KitchenEtaWidgetViewModel eta, RealtimeService realTime)
    {
        Forecast = forecast; Suggestion = suggestion; Alerts = alerts; Eta = eta;
        _realTime = realTime;

        _realTime.KitchenAlert += OnKitchenAlert;
        _realTime.MiseEnPlaceAlert += OnMiseEnPlaceAlert;

        _refreshTimer = new System.Timers.Timer(60_000) { AutoReset = true };
        _refreshTimer.Elapsed += (_, _) => Dispatcher.UIThread.InvokeAsync(RefreshAllAsync);
        _refreshTimer.Start();

        _ = RefreshAllAsync();
    }

    private async Task RefreshAllAsync() =>
        await Task.WhenAll(Forecast.InitializeAsync(), Suggestion.InitializeAsync(), Alerts.InitializeAsync(), Eta.InitializeAsync());

    /// <summary>The <c>KitchenAlert</c> handler. Internal so the unit test can call it directly:
    /// the hub connection is not started in tests. A named method so <see cref="Dispose"/> can
    /// unsubscribe it.</summary>
    internal async Task OnKitchenAlert(string message, string severity) =>
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var sev = Enum.TryParse<AlertSeverity>(severity, true, out var s) ? s : AlertSeverity.Info;
            Alerts.Prepend(new AlertDto(Guid.NewGuid(), message, sev, null, "Order", DateTimeOffset.Now));
        });

    /// <summary>Named for the same reason as <see cref="OnKitchenAlert"/> — <see cref="Dispose"/>
    /// needs a stable delegate reference to unsubscribe.</summary>
    private async Task OnMiseEnPlaceAlert(string message) =>
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            Alerts.Prepend(new AlertDto(Guid.NewGuid(), message, AlertSeverity.Info, null, "mise_en_place", DateTimeOffset.Now));
        });

    public void Dispose()
    {
        _realTime.KitchenAlert -= OnKitchenAlert;
        _realTime.MiseEnPlaceAlert -= OnMiseEnPlaceAlert;
        _refreshTimer.Dispose();
    }
}
