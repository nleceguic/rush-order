using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Core.Dashboard;

namespace RushOrder.Desktop.Avalonia.ViewModels.Dashboard;

public sealed partial class ActiveOrdersWidgetViewModel : WidgetViewModelBase
{
    private readonly DashboardDataService _data;
    private readonly INavigationService _nav;

    [ObservableProperty] private int _waiting;
    [ObservableProperty] private int _preparing;
    [ObservableProperty] private int _ready;
    [ObservableProperty] private int _total;

    public ActiveOrdersWidgetViewModel(DashboardDataService data, INavigationService nav)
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
        Waiting = kpi.OrdersWaiting;
        Preparing = kpi.OrdersPreparing;
        Ready = kpi.OrdersReady;
        Total = Waiting + Preparing + Ready;
        if (Total == 0) ShowEmpty(); else ShowReady();
    }

    /// <summary>Real-time entry point for <c>OrderReceived</c>: counts the order as waiting
    /// without re-fetching. Ignored while the widget shows an error, since there is no baseline
    /// to add to.</summary>
    public void RegisterNewOrder()
    {
        if (State is not (WidgetLoadState.Ready or WidgetLoadState.Empty)) return;
        Waiting++;
        Total++;
        ShowReady();
    }

    [RelayCommand]
    private void Navigate() => _nav.NavigateTo("orders/kanban");
}
