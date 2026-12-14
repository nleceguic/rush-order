using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Tables;

namespace RushOrder.Desktop.Avalonia.ViewModels.Tables;

public sealed record TableLine(string Quantity, string Name, string Price);

/// <summary>What the main button of the detail panel does for the selected table.</summary>
public enum TablePrimaryAction { None, Open, ViewOrder, Charge, AddDishes, MarkClean }

/// <summary>The side panel: the selected table, who sits there and the dishes on their bill.</summary>
public sealed partial class TableDetailViewModel : WidgetViewModelBase
{
    private readonly RestaurantGateway _gateway;
    private readonly TimeProvider _time;

    [ObservableProperty] private TableItemViewModel? _table;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private StatusKind _kind;
    [ObservableProperty] private string _stateLabel = "";
    [ObservableProperty] private string _meta = "";
    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private bool _hasOrder;
    [ObservableProperty] private string _emptyTitle = "";
    [ObservableProperty] private string _emptyText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowsAddDishes))] private TablePrimaryAction _primaryAction;
    [ObservableProperty] private string _primaryLabel = "";
    [ObservableProperty] private bool _showsTableActions;

    /// <summary>Not when the main button already adds dishes.</summary>
    public bool ShowsAddDishes => PrimaryAction != TablePrimaryAction.AddDishes;

    public ObservableCollection<TableLine> Lines { get; } = [];

    /// <summary>The newest unpaid round, which "Ver pedido" opens.</summary>
    public Guid? CurrentOrderId { get; private set; }

    public bool HasTable => Table is not null;

    public TableDetailViewModel(RestaurantGateway gateway, TimeProvider time)
    {
        _gateway = gateway;
        _time = time;
        State = WidgetLoadState.Empty;
    }

    partial void OnTableChanged(TableItemViewModel? value) => OnPropertyChanged(nameof(HasTable));

    /// <summary>Shows another table, or the same one again after it changed.</summary>
    public Task ShowAsync(TableItemViewModel? table)
    {
        if (!ReferenceEquals(table, Table))
        {
            Table = table;
            Lines.Clear();
            CurrentOrderId = null;
            HasOrder = false;
            if (table is not null) State = WidgetLoadState.Loading;
        }
        return RefreshAsync();
    }

    protected override async Task LoadAsync()
    {
        var table = Table;
        if (table is null)
        {
            ShowEmpty();
            return;
        }

        BeginLoad();
        var result = await _gateway.GetTableSummaryAsync(table.Id);
        // The selection moved on while this table loaded; the next load is already queued.
        if (!ReferenceEquals(table, Table)) return;
        if (result.Error is { } error)
        {
            ShowFailure(error);
            return;
        }

        Apply(table, result.Value!);
        ShowReady();
    }

    private void Apply(TableItemViewModel table, TableSummaryDto summary)
    {
        var now = _time.GetLocalNow();
        Title = summary.Name;
        Kind = TableFormat.Kind(summary.Status, summary.BillRequested);
        StateLabel = TableFormat.Label(Kind);
        Meta = MetaFor(summary, table, now);

        var lines = summary.Orders
            .SelectMany(o => o.Items)
            .Select(i => new TableLine($"{i.Quantity}×", i.Name, TableFormat.Money(i.LineTotal)))
            .ToList();
        Lines.Clear();
        foreach (var line in lines) Lines.Add(line);

        HasOrder = summary.Orders.Count > 0;
        var owes = summary.Orders.Any(o => !o.IsPaid);
        CurrentOrderId = summary.Orders.LastOrDefault()?.Id;
        // Guests who paid as they ordered are still waiting for their food: nothing left to charge.
        TotalText = HasOrder && !owes ? "Pagado" : TableFormat.Money(summary.Total);
        (EmptyTitle, EmptyText) = EmptyFor(Kind);

        PrimaryAction = Kind switch
        {
            StatusKind.Free or StatusKind.Booked => TablePrimaryAction.Open,
            StatusKind.Cleaning => TablePrimaryAction.MarkClean,
            StatusKind.BillRequested when owes => TablePrimaryAction.Charge,
            StatusKind.Occupied or StatusKind.BillRequested when HasOrder => TablePrimaryAction.ViewOrder,
            StatusKind.Occupied or StatusKind.BillRequested => TablePrimaryAction.AddDishes,
            _ => TablePrimaryAction.None,
        };
        PrimaryLabel = PrimaryAction switch
        {
            TablePrimaryAction.Open => "Abrir mesa",
            TablePrimaryAction.ViewOrder => "Ver pedido",
            TablePrimaryAction.Charge => $"Cobrar {TotalText}",
            TablePrimaryAction.AddDishes => "Añadir platos",
            TablePrimaryAction.MarkClean => "Marcar limpia",
            _ => "",
        };
        ShowsTableActions = Kind is StatusKind.Occupied or StatusKind.BillRequested;
    }

    private static string MetaFor(TableSummaryDto summary, TableItemViewModel table, DateTimeOffset now)
    {
        var zone = summary.Zone is { Length: > 0 } z ? $" · zona {z}" : "";
        switch (summary.Status)
        {
            case "Occupied":
                var parts = new List<string>();
                if (summary.GuestCount is { } guests) parts.Add(TableFormat.Guests(guests));
                if (summary.OccupiedSince is { } since)
                    parts.Add($"{(parts.Count == 0 ? "Sentados" : "sentados")} a las {TableFormat.Clock(since.ToOffset(now.Offset))}");
                if (summary.WaiterName is { Length: > 0 } waiter) parts.Add(TableFormat.ShortName(waiter));
                return parts.Count > 0 ? string.Join(" · ", parts) : $"Capacidad {summary.Capacity}{zone}";
            case "Reserved" when table.NextReservationAt is { } at:
                return $"Reservada para las {TableFormat.Clock(at.ToOffset(now.Offset))} · capacidad {summary.Capacity}";
            default:
                return $"Capacidad {summary.Capacity}{zone}";
        }
    }

    private static (string Title, string Text) EmptyFor(StatusKind kind) => kind switch
    {
        StatusKind.Booked => ("Mesa reservada", "Ábrela cuando lleguen los clientes de la reserva."),
        StatusKind.Cleaning => ("Por limpiar", "Los clientes ya se han ido. Márcala limpia cuando esté lista."),
        StatusKind.Occupied or StatusKind.BillRequested =>
            ("Sin pedido todavía", "La mesa está abierta. Añade platos o deja que pidan desde el QR."),
        _ => ("Sin pedido abierto", "Sienta a los clientes y abre la mesa, o deja que pidan desde el QR."),
    };
}
