using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Reservations;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Tables;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

public sealed record ReservationRow(Guid Id, string Time, string Name, string Detail, string Table);

/// <summary>"Próximas reservas": today's next bookings, read only.</summary>
public sealed partial class ReservationsViewModel : WidgetViewModelBase
{
    public const int Shown = 4;

    private readonly ReservationsApiClient _reservations;
    private readonly TablesApiClient _tables;
    private readonly SessionState _session;
    private readonly TimeProvider _time;
    private readonly INavigationService _nav;

    public ObservableCollection<ReservationRow> Rows { get; } = [];

    /// <summary>The restaurant's tables as last read, for the search.</summary>
    public IReadOnlyList<TableDto> Tables { get; private set; } = [];

    public ReservationsViewModel(
        ReservationsApiClient reservations, TablesApiClient tables, SessionState session, TimeProvider time,
        INavigationService nav)
    {
        _reservations = reservations;
        _tables = tables;
        _session = session;
        _time = time;
        _nav = nav;
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var restaurantId = _session.CurrentRestaurant?.Id;
        var now = _time.GetLocalNow();
        var bookings = _reservations.GetReservationsAsync(restaurantId, new DateTimeOffset(now.Date, now.Offset));
        var tables = _tables.GetTablesAsync(restaurantId);
        var (bookingsResult, tablesResult) = (await bookings, await tables);

        var error = bookingsResult.Error ?? tablesResult.Error;
        if (error is not null)
        {
            ShowFailure(error);
            return;
        }

        Tables = tablesResult.Value!;
        var names = Tables.ToDictionary(t => t.Id, t => t.Name);
        var next = bookingsResult.Value!
            .Where(r => r.ReservedAt >= now && r.Status is "Pending" or "Confirmed")
            .OrderBy(r => r.ReservedAt)
            .Take(Shown)
            .Select(r => new ReservationRow(
                r.Id,
                TimeZoneInfo.ConvertTime(r.ReservedAt, _time.LocalTimeZone).ToString("HH:mm", AppCulture.Spanish),
                r.GuestName,
                r.Notes is { Length: > 0 } notes ? $"{People(r.PartySize)} · {notes}" : People(r.PartySize),
                r.TableId is { } id && names.TryGetValue(id, out var name) ? name : "Sin mesa"))
            .ToList();

        CollectionSync.Sync(Rows, next, r => r.Id, r => r.Id, r => r, (_, _) => { });
        for (var i = 0; i < next.Count; i++)
            if (Rows[i] != next[i]) Rows[i] = next[i];

        if (Rows.Count == 0) ShowEmpty(); else ShowReady();
    }

    private static string People(int count) => count == 1 ? "1 persona" : $"{count} personas";

    [RelayCommand]
    private void OpenFloorPlan() => _nav.NavigateTo(Routes.Tables);
}
