using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

/// <summary>One hour of the chart: what the forecast expected and what was sold, in units.</summary>
public sealed record ForecastBar(int Hour, double Predicted, double Actual)
{
    public string Label => Hour.ToString("00", AppCulture.Spanish);
}

/// <summary>"Previsión de hoy": the forecast beside what has been sold, and the day's advice drawn
/// from the forecast's busiest hour and dish.</summary>
public sealed partial class ForecastViewModel : WidgetViewModelBase
{
    // How far ahead of the peak the advice asks for the dish to be ready.
    private static readonly TimeSpan PrepLead = TimeSpan.FromMinutes(15);

    private readonly AnalyticsApiClient _analytics;
    private readonly SessionState _session;

    [ObservableProperty] private IReadOnlyList<ForecastBar> _bars = [];
    [ObservableProperty] private bool _hasForecast;
    [ObservableProperty] private string _adviceTitle = "";
    [ObservableProperty] private string _adviceText = "";

    public ForecastViewModel(AnalyticsApiClient analytics, SessionState session)
    {
        _analytics = analytics;
        _session = session;
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var result = await _analytics.GetHomeForecastAsync(_session.CurrentRestaurant?.Id);
        if (!result.IsSuccess)
        {
            ShowFailure(result.Error!);
            return;
        }

        var forecast = result.Value!;
        var bars = forecast.Hours.Select(h => new ForecastBar(h.Hour, (double)(h.Predicted ?? 0), h.Actual)).ToList();
        // A periodic refresh with nothing new must not hand the chart a new list to redraw.
        if (!bars.SequenceEqual(Bars)) Bars = bars;
        HasForecast = forecast.HasForecast;
        (AdviceTitle, AdviceText) = Advice(forecast);

        if (bars.Count == 0) ShowEmpty(); else ShowReady();
    }

    /// <summary>A bold title and the sentence that follows it; the text starts with its own
    /// punctuation so the two read as one line.</summary>
    public static (string Title, string Text) Advice(HomeForecast forecast)
    {
        if (forecast is not { HasForecast: true, PeakHour: { } peak })
            return ("Aún no hay previsión para hoy",
                ". El motor de previsión necesita unas semanas de ventas para estimar cada hora; mientras tanto, las barras muestran lo vendido.");

        var title = $"Pico previsto entre las {peak:00}:00 y las {(peak + 1) % 24:00}:00";
        var text = $" (unos {Math.Round(forecast.PeakPredicted ?? 0):0} platos).";
        if (forecast.TopProduct is { } top)
        {
            var readyBy = TimeOnly.FromTimeSpan(TimeSpan.FromHours(peak)).Add(-PrepLead);
            text += $" {top.Name} es lo que más se pedirá hoy (unas {Math.Round(top.PredictedQuantity):0} raciones):" +
                    $" conviene tener {top.RecommendedPrep:0} preparadas antes de las {readyBy:HH:mm}.";
        }
        return (title, text);
    }
}
