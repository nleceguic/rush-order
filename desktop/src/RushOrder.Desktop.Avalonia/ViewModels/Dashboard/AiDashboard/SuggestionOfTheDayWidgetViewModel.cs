using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Dashboard.AiDashboard;

public sealed partial class SuggestionOfTheDayWidgetViewModel : WidgetViewModelBase
{
    private readonly AnalyticsApiClient _analytics;
    private readonly SessionState _session;
    private readonly TimeProvider _time;

    [ObservableProperty] private string? _productName;
    [ObservableProperty] private string _detailText = "";

    public SuggestionOfTheDayWidgetViewModel(AnalyticsApiClient analytics, SessionState session, TimeProvider time)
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

        // No top product means there is not enough history for a forecast yet.
        var top = result.Value!.Summary.TopProducts.FirstOrDefault();
        ProductName = top?.Name;
        DetailText = top is not null ? $"~{Math.Round(top.PredictedQuantity)} unidades previstas hoy — destácalo" : "";
        if (top is null) ShowEmpty(); else ShowReady();
    }
}
