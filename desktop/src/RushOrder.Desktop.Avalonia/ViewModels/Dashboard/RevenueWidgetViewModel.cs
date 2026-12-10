using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Avalonia.Animations;
using RushOrder.Desktop.Core.Dashboard;

namespace RushOrder.Desktop.Avalonia.ViewModels.Dashboard;

public sealed partial class RevenueWidgetViewModel : WidgetViewModelBase
{
    private readonly DashboardDataService _data;
    private IDisposable? _counterAnimation;

    [ObservableProperty] private double _revenueToday;
    [ObservableProperty] private string _deltaText = "—";
    /// <summary>Null when there is nothing to compare with.</summary>
    [ObservableProperty] private bool? _deltaIsUp;
    [ObservableProperty] private IReadOnlyList<decimal> _hourly = [];

    public RevenueWidgetViewModel(DashboardDataService data) => _data = data;

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var result = await _data.GetKpiAsync();
        if (!result.IsSuccess)
        {
            ShowFailure(result.Error!);
            return;
        }

        ApplyKpi(result.Value!);
        ShowReady();
    }

    private void ApplyKpi(DashboardKpi kpi)
    {
        var target = (double)kpi.RevenueToday;
        _counterAnimation?.Dispose();
        _counterAnimation = KpiValueTransition.Animate(RevenueToday, target, TimeSpan.FromMilliseconds(500),
            value => RevenueToday = value);

        if (kpi.RevenueYesterday == 0)
        {
            DeltaIsUp = null;
            DeltaText = WidgetMessages.NoSalesYesterday;
        }
        else
        {
            var change = (kpi.RevenueToday - kpi.RevenueYesterday) / kpi.RevenueYesterday * 100;
            DeltaIsUp = change >= 0;
            DeltaText = WidgetMessages.VersusYesterday(change);
        }
        Hourly = kpi.RevenueByHour;
    }
}
