using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

/// <summary>The four figures at the top of the home screen. They come from one call, so they
/// load and fail together.</summary>
public sealed partial class HomeKpisViewModel : WidgetViewModelBase
{
    private readonly AnalyticsApiClient _analytics;
    private readonly SessionState _session;
    private readonly TimeProvider _time;

    [ObservableProperty] private string _salesText = "";
    [ObservableProperty] private string _salesDetail = "";
    [ObservableProperty] private Trend _salesTrend;
    [ObservableProperty] private string _activeText = "";
    [ObservableProperty] private string _activeDetail = "";
    [ObservableProperty] private string _occupancyText = "";
    [ObservableProperty] private string _occupancyDetail = "";
    [ObservableProperty] private string _ticketText = "";
    [ObservableProperty] private string _ticketDetail = "";
    [ObservableProperty] private Trend _ticketTrend;

    /// <summary>Lunch, Dinner or Closed as the API reports it; null until the first answer.</summary>
    [ObservableProperty] private string? _service;

    public HomeKpisViewModel(AnalyticsApiClient analytics, SessionState session, TimeProvider time)
    {
        _analytics = analytics;
        _session = session;
        _time = time;
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var result = await _analytics.GetHomeSummaryAsync(_session.CurrentRestaurant?.Id);
        if (!result.IsSuccess)
        {
            ShowFailure(result.Error!);
            return;
        }

        Apply(result.Value!);
        ShowReady();
    }

    private void Apply(HomeSummary s)
    {
        Service = s.Service;

        SalesText = HomeFormat.Money(s.SalesToday);
        var day = HomeFormat.DayName(_time.GetLocalNow().DayOfWeek);
        if (s.SalesLastWeek > 0)
        {
            var change = (s.SalesToday - s.SalesLastWeek) / s.SalesLastWeek * 100;
            SalesDetail = $"{HomeFormat.SignedPercent(change)} frente al {day} pasado";
            SalesTrend = change >= 0 ? Trend.Up : Trend.Down;
        }
        else
        {
            SalesDetail = $"Sin ventas el {day} pasado a esta hora";
            SalesTrend = Trend.Neutral;
        }

        ActiveText = s.ActiveOrders.ToString(AppCulture.Spanish);
        ActiveDetail = $"{s.InKitchenOrders} en cocina · {s.ReadyOrders} listos para servir";

        OccupancyText = s.TablesTotal > 0 ? HomeFormat.Percent(100m * s.TablesOccupied / s.TablesTotal) : "—";
        OccupancyDetail = s.TablesTotal > 0 ? $"{s.TablesOccupied} de {s.TablesTotal} mesas" : "No hay mesas dadas de alta";

        TicketText = HomeFormat.Money(s.AvgTicketToday);
        if (s.AvgTicketBaseline is { } baseline && s.AvgTicketToday > 0)
        {
            var delta = s.AvgTicketToday - baseline;
            TicketDetail = $"{HomeFormat.SignedMoney(delta)} frente a la media";
            TicketTrend = delta >= 0 ? Trend.Up : Trend.Down;
        }
        else
        {
            TicketDetail = s.AvgTicketBaseline is null ? "Sin historial para comparar" : "Aún sin ventas hoy";
            TicketTrend = Trend.Neutral;
        }
    }
}
