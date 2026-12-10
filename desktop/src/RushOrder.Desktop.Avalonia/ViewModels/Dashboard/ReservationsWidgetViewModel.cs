using System.Collections.ObjectModel;
using RushOrder.Desktop.Core.Dashboard;

namespace RushOrder.Desktop.Avalonia.ViewModels.Dashboard;

public sealed partial class ReservationsWidgetViewModel : WidgetViewModelBase
{
    private readonly DashboardDataService _data;

    public ObservableCollection<ReservationRowViewModel> Reservations { get; } = [];

    public ReservationsWidgetViewModel(DashboardDataService data) => _data = data;

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var result = await _data.GetUpcomingReservationsAsync();
        Reservations.Clear();
        if (!result.IsSuccess)
        {
            ShowFailure(result.Error!);
            return;
        }

        foreach (var r in result.Value!) Reservations.Add(new ReservationRowViewModel(r));
        if (Reservations.Count == 0) ShowEmpty(); else ShowReady();
    }
}
