using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Core.Dashboard;

namespace RushOrder.Desktop.Avalonia.ViewModels.Dashboard;

public sealed partial class TablesWidgetViewModel : WidgetViewModelBase
{
    private readonly DashboardDataService _data;
    private readonly INavigationService _nav;

    [ObservableProperty] private int _occupied;
    [ObservableProperty] private int _total;
    [ObservableProperty] private double _avgOccupancyMinutes;

    public TablesWidgetViewModel(DashboardDataService data, INavigationService nav)
    {
        _data = data;
        _nav = nav;
    }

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
        Occupied = kpi.TablesOccupied;
        Total = kpi.TablesTotal;
        AvgOccupancyMinutes = kpi.AvgOccupancyMinutes;
        if (Total == 0) ShowEmpty(); else ShowReady();
    }

    /// <summary>Real-time entry point for <c>TableStatusChanged</c>. Only patches figures that
    /// came from the API; while the widget shows an error there is nothing to patch.</summary>
    public void ApplyTableStatus(string status)
    {
        if (State != WidgetLoadState.Ready) return;
        if (status == "Occupied" && Occupied < Total) Occupied++;
        else if (status is "Free" or "Cleaning" && Occupied > 0) Occupied--;
    }

    [RelayCommand]
    private void Navigate() => _nav.NavigateTo("tables/floorplan");
}
