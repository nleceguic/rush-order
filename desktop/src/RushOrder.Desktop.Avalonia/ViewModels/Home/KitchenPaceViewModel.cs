using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

/// <summary>"Ritmo de cocina": today's average time from order to ready against the target.</summary>
public sealed partial class KitchenPaceViewModel : WidgetViewModelBase
{
    private readonly AnalyticsApiClient _analytics;
    private readonly SessionState _session;
    private readonly INavigationService _nav;

    [ObservableProperty] private string _averageText = "";
    [ObservableProperty] private double _averageMinutes;
    [ObservableProperty] private double _targetMinutes;
    [ObservableProperty] private string _detail = "";

    public KitchenPaceViewModel(AnalyticsApiClient analytics, SessionState session, INavigationService nav)
    {
        _analytics = analytics;
        _session = session;
        _nav = nav;
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var result = await _analytics.GetKitchenPaceAsync(_session.CurrentRestaurant?.Id);
        if (!result.IsSuccess)
        {
            ShowFailure(result.Error!);
            return;
        }

        var pace = result.Value!;
        TargetMinutes = pace.TargetMinutes;
        var over = pace.OverTargetNow switch
        {
            0 => "ninguno lo supera ahora mismo",
            1 => "1 pedido lo supera ahora mismo",
            var n => $"{n} pedidos lo superan ahora mismo",
        };
        Detail = $"Objetivo: {pace.TargetMinutes} min · {over}";

        if (pace.AverageMinutesToday is not { } average)
        {
            ShowEmpty();
            return;
        }

        AverageMinutes = (double)average;
        AverageText = Math.Round(average, MidpointRounding.AwayFromZero).ToString("0", AppCulture.Spanish);
        ShowReady();
    }

    [RelayCommand]
    private void OpenKitchen() => _nav.NavigateTo(Routes.Kitchen);
}
