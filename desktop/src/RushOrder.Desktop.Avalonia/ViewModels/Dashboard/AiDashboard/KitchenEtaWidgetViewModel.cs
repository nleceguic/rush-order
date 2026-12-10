using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Dashboard.AiDashboard;

public sealed partial class KitchenEtaWidgetViewModel : WidgetViewModelBase
{
    private readonly AnalyticsApiClient _analytics;
    private readonly SessionState _session;

    [ObservableProperty] private string _averageMinutesText = "—";
    [ObservableProperty] private string _captionText = "";

    public KitchenEtaWidgetViewModel(AnalyticsApiClient analytics, SessionState session)
    {
        _analytics = analytics;
        _session = session;
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var result = await _analytics.GetKitchenEtaAsync(_session.CurrentRestaurant?.Id);
        if (!result.IsSuccess)
        {
            ShowFailure(result.Error!);
            return;
        }

        if (result.Value! is { AverageMinutes: { } minutes } eta)
        {
            AverageMinutesText = $"{Math.Round(minutes, MidpointRounding.AwayFromZero)} min";
            CaptionText = $"últimos {eta.SampleSize} pedidos";
            ShowReady();
        }
        else
        {
            ShowEmpty();
        }
    }
}
