using CommunityToolkit.Mvvm.ComponentModel;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Dashboard.AiDashboard;

public sealed partial class TodayForecastWidgetViewModel : WidgetViewModelBase
{
    private readonly AnalyticsApiClient _analytics;
    private readonly SessionState _session;
    private readonly TimeProvider _time;

    [ObservableProperty] private ISeries[] _series = [];
    [ObservableProperty] private string[] _xLabels = [];

    public TodayForecastWidgetViewModel(AnalyticsApiClient analytics, SessionState session, TimeProvider time)
    {
        _analytics = analytics;
        _session = session;
        _time = time;
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var today = DateOnly.FromDateTime(_time.GetLocalNow().Date);
        var result = await _analytics.GetDemandForecastAsync(_session.CurrentRestaurant?.Id, today);
        if (!result.IsSuccess)
        {
            ShowFailure(result.Error!);
            return;
        }

        var ordered = result.Value!.Hourly.OrderBy(h => h.Hour).ToList();
        Series = [new ColumnSeries<double> { Values = ordered.Select(h => (double)h.PredictedOrders).ToArray(), Name = "Pedidos" }];
        XLabels = ordered.Select(h => $"{h.Hour}h").ToArray();
        // No hourly rows means there is not enough history for a forecast yet.
        if (ordered.Count == 0) ShowEmpty(); else ShowReady();
    }
}
