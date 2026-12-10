using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

/// <summary>"Pedidos en curso": the newest open orders. The full list stays available to the
/// search and to the late-order alerts.</summary>
public sealed partial class ActiveOrdersViewModel : WidgetViewModelBase
{
    /// <summary>Enough to see what just came in; the board shows the rest.</summary>
    public const int VisibleRows = 6;

    private readonly AnalyticsApiClient _analytics;
    private readonly SessionState _session;
    private readonly TimeProvider _time;
    private readonly INavigationService _nav;

    [ObservableProperty] private int _targetMinutes;
    [ObservableProperty] private string _moreText = "";

    public ObservableCollection<ActiveOrderRowViewModel> Rows { get; } = [];

    /// <summary>Every open order of the last answer, newest first.</summary>
    public IReadOnlyList<ActiveOrder> Orders { get; private set; } = [];

    /// <summary>Raised after each answer and after each clock tick, once rows are up to date.</summary>
    public event Action? Changed;

    public ActiveOrdersViewModel(
        AnalyticsApiClient analytics, SessionState session, TimeProvider time, INavigationService nav)
    {
        _analytics = analytics;
        _session = session;
        _time = time;
        _nav = nav;
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var result = await _analytics.GetActiveOrdersAsync(_session.CurrentRestaurant?.Id);
        if (!result.IsSuccess)
        {
            ShowFailure(result.Error!);
            Changed?.Invoke();
            return;
        }

        var board = result.Value!;
        TargetMinutes = board.KitchenTargetMinutes;
        Orders = board.Orders;
        var now = _time.GetUtcNow();
        CollectionSync.Sync(Rows, board.Orders.Take(VisibleRows).ToList(), o => o.Id, r => r.Id,
            o => new ActiveOrderRowViewModel(o, TargetMinutes, now),
            (row, o) => row.Update(o, TargetMinutes, now));
        var hidden = board.Orders.Count - VisibleRows;
        MoreText = hidden switch
        {
            <= 0 => "",
            1 => "1 pedido más en el tablero",
            _ => $"{hidden} pedidos más en el tablero",
        };

        if (board.Orders.Count == 0) ShowEmpty(); else ShowReady();
        Changed?.Invoke();
    }

    /// <summary>Moves every row's time on without asking the API.</summary>
    public void Tick()
    {
        var now = _time.GetUtcNow();
        foreach (var row in Rows) row.Tick(TargetMinutes, now);
        Changed?.Invoke();
    }

    [RelayCommand]
    private void OpenBoard() => _nav.NavigateTo(Routes.Orders);

    [RelayCommand]
    private void OpenOrder(ActiveOrderRowViewModel row) => _nav.NavigateTo(Routes.Orders, row.Id);
}
