using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Avalonia.ViewModels.Tables;
using RushOrder.Desktop.Core.Orders;

namespace RushOrder.Desktop.Avalonia.ViewModels.Orders;

public sealed record CardLine(string Quantity, string Name, string Detail)
{
    public bool HasDetail => Detail.Length > 0;
}

/// <summary>One order on the board.</summary>
public sealed partial class OrderCardViewModel : ObservableObject
{
    private BoardOrderDto _order;

    [ObservableProperty] private string _timeText = "";
    [ObservableProperty] private bool _isLate;
    [ObservableProperty] private bool _isBusy;

    public OrderCardViewModel(BoardOrderDto order, DateTimeOffset now, int targetMinutes)
    {
        _order = order;
        Tick(now, targetMinutes);
    }

    public BoardOrderDto Order => _order;
    public Guid Id => _order.Id;
    public Guid TableId => _order.TableId;
    public OrderStatus Status => _order.Status;
    public string TableName => _order.TableName;
    public string SourceLabel => OrderFormat.Source(_order.Source);
    public string Meta => string.Join(" · ", ((string?[])[_order.OrderNumber, _order.GuestCount is { } guests ? TableFormat.Pax(guests) : null])
        .Where(t => !string.IsNullOrEmpty(t)));
    public bool HasMeta => Meta.Length > 0;

    /// <summary>Placed or moved on here without the network, and still to be sent.</summary>
    public bool IsUnsent => _order.IsUnsent;

    public IReadOnlyList<CardLine> Lines => [.. _order.Items.Select(i => new CardLine(
        OrderFormat.Quantity(i.Quantity), i.Name, OrderFormat.LineDetail(i.Modifiers, i.Notes)))];
    public string? Note => _order.Notes;
    public bool HasNote => !string.IsNullOrWhiteSpace(_order.Notes);
    public string TotalText => OrderFormat.Money(_order.Total);

    /// <summary>The bill is settled and only the kitchen still owes the order.</summary>
    public bool IsPaid => _order.IsPaid;

    public string ActionLabel => OrderColumnViewModel.ActionFor(_order.Status);
    // An order placed without the network has no number until the server gives it one.
    public string AccessibleName =>
        $"{TableName}, pedido {(string.IsNullOrEmpty(_order.OrderNumber) ? "nuevo" : _order.OrderNumber)}{(IsUnsent ? " sin enviar" : "")}, {TimeText}{(IsLate ? ", con retraso" : "")}, {TotalText}";

    public void Update(BoardOrderDto order, DateTimeOffset now, int targetMinutes)
    {
        _order = order;
        Tick(now, targetMinutes);
        // Everything above is read from the order.
        OnPropertyChanged(string.Empty);
    }

    public void Tick(DateTimeOffset now, int targetMinutes)
    {
        var waited = now - _order.PlacedAt;
        IsLate = _order.Status is OrderStatus.Pending or OrderStatus.Confirmed or OrderStatus.Preparing
                 && waited > TimeSpan.FromMinutes(targetMinutes);
        TimeText = _order.Status switch
        {
            OrderStatus.Pending or OrderStatus.Confirmed => OrderFormat.Ago(waited),
            OrderStatus.Preparing => HomeFormat.Minutes(waited),
            OrderStatus.Ready => $"listo {OrderFormat.Ago(now - _order.StatusChangedAt)}",
            _ => $"servido {HomeFormat.Clock(_order.StatusChangedAt.ToOffset(now.Offset))}",
        };
        OnPropertyChanged(nameof(AccessibleName));
    }
}

/// <summary>One column of the board: the orders in one stage of their way from the table to the till.</summary>
public sealed partial class OrderColumnViewModel : ObservableObject
{
    private readonly Func<OrderStatus, bool> _holds;

    public StatusKind Kind { get; }
    public string Title { get; }
    public ObservableCollection<OrderCardViewModel> Cards { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private int _count;

    public bool IsEmpty => Count == 0;

    private OrderColumnViewModel(StatusKind kind, string title, Func<OrderStatus, bool> holds)
    {
        Kind = kind;
        Title = title;
        _holds = holds;
    }

    public static IReadOnlyList<OrderColumnViewModel> Board() =>
    [
        new(StatusKind.New, "Nuevos", s => s is OrderStatus.Pending or OrderStatus.Confirmed),
        new(StatusKind.Cooking, "En cocina", s => s == OrderStatus.Preparing),
        new(StatusKind.Ready, "Listos para servir", s => s == OrderStatus.Ready),
        new(StatusKind.Served, "Servidos", s => s == OrderStatus.Served),
    ];

    public static string ActionFor(OrderStatus status) => status switch
    {
        OrderStatus.Pending or OrderStatus.Confirmed => "Enviar a cocina",
        OrderStatus.Preparing => "Marcar listo",
        OrderStatus.Ready => "Marcar servido",
        _ => "Cobrar",
    };

    public void Show(IEnumerable<BoardOrderDto> orders, DateTimeOffset now, int targetMinutes)
    {
        var mine = orders.Where(o => _holds(o.Status)).ToList();
        CollectionSync.Sync(Cards, mine, o => o.Id, c => c.Id,
            o => new OrderCardViewModel(o, now, targetMinutes), (c, o) => c.Update(o, now, targetMinutes));
        Count = mine.Count;
    }
}
