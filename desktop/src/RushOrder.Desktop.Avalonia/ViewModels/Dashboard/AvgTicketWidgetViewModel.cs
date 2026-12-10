using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Core.Dashboard;

namespace RushOrder.Desktop.Avalonia.ViewModels.Dashboard;

public sealed partial class AvgTicketWidgetViewModel : WidgetViewModelBase
{
    private readonly DashboardDataService _data;

    [ObservableProperty] private decimal _today;
    [ObservableProperty] private string _deltaText = "";
    /// <summary>Null when there is nothing to compare with.</summary>
    [ObservableProperty] private bool? _deltaIsUp;

    public AvgTicketWidgetViewModel(DashboardDataService data) => _data = data;

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var result = await _data.GetKpiAsync();
        if (!result.IsSuccess)
        {
            ShowFailure(result.Error!);
            return;
        }

        var kpi = result.Value!;
        Today = kpi.AvgTicketToday;
        if (kpi.AvgTicketChangePercent is { } change)
        {
            DeltaIsUp = change >= 0;
            DeltaText = WidgetMessages.VersusYesterday(change);
        }
        else
        {
            DeltaIsUp = null;
            DeltaText = WidgetMessages.NoSalesYesterday;
        }
        ShowReady();
    }
}
