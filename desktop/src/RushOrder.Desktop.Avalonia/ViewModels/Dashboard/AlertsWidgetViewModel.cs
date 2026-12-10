using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Core.Dashboard;

namespace RushOrder.Desktop.Avalonia.ViewModels.Dashboard;

public sealed partial class AlertsWidgetViewModel : WidgetViewModelBase
{
    private readonly DashboardDataService _data;
    private readonly INavigationService _nav;

    public ObservableCollection<AlertRowViewModel> Alerts { get; } = [];

    public AlertsWidgetViewModel(DashboardDataService data, INavigationService nav)
    {
        _data = data;
        _nav = nav;
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var result = await _data.GetAlertsAsync();
        if (!result.IsSuccess)
        {
            Alerts.Clear();
            ShowFailure(result.Error!);
            return;
        }

        Alerts.Clear();
        foreach (var alert in result.Value!) Alerts.Add(new AlertRowViewModel(alert));
        if (Alerts.Count == 0) ShowEmpty(); else ShowReady();
    }

    /// <summary>Real-time entry point: <c>KitchenAlert</c> and <c>MiseEnPlaceAlert</c> add a row
    /// without re-fetching. A live alert is real data, so an empty list becomes ready.</summary>
    public void Prepend(AlertDto alert)
    {
        Alerts.Insert(0, new AlertRowViewModel(alert));
        if (State == WidgetLoadState.Empty) ShowReady();
    }

    [RelayCommand]
    private void RowClicked(AlertRowViewModel row)
    {
        var routeKey = row.Source.ResourceType switch
        {
            "Product" => "menu/products",
            "Order" => "orders/kanban",
            _ => null, // Reservation and mise en place alerts have no screen to open yet.
        };
        if (routeKey is not null) _nav.NavigateTo(routeKey, row.Source.ResourceId);
    }
}
