using RushOrder.Desktop.Core.Orders;

namespace RushOrder.Desktop.Core.Offline;

public enum PendingKind { OpenTable, PlaceOrder, ChangeStatus }

/// <summary>A dish of an order the API does not have yet, with what the screens need to show it.</summary>
/// <param name="UnitPrice">With the supplements of its options.</param>
public sealed record PendingLine(
    Guid Id, Guid ProductId, Guid? CategoryId, string Name, int Quantity, decimal UnitPrice,
    IReadOnlyList<string> Options, IReadOnlyList<Guid> OptionIds, string? Notes);

public sealed record PendingOrder(Guid TableId, string TableName, IReadOnlyList<PendingLine> Lines, string? Notes);

public enum ConflictKind
{
    OrderCancelled,
    OrderPaid,
    /// <summary>It went back to the kitchen after this terminal saw it ready.</summary>
    OrderRecalled,
    /// <summary>Some dishes can no longer be ordered.</summary>
    DishesGone,
    /// <summary>The API said no, for the reason in the code or the status.</summary>
    Refused,
}

/// <param name="ServerStatus">Where the order is now.</param>
/// <param name="Reason">Why it was cancelled, if someone wrote it.</param>
/// <param name="GoneLines">The lines that cannot be ordered.</param>
public sealed record PendingConflict(
    ConflictKind Kind, OrderStatus? ServerStatus = null, string? Reason = null, IReadOnlyList<Guid>? GoneLines = null,
    string? Code = null, int? StatusCode = null);

/// <summary>Something done at this terminal that the API does not know yet.</summary>
/// <param name="Id">For an order, also the id it is placed under, so that sending it twice places it once.</param>
/// <param name="TargetId">The order, or the table being opened. An order not placed yet goes by its
/// change's id.</param>
/// <param name="Label">What it is about, for the person: "Mesa 4 · #2026-0851".</param>
public sealed record PendingChange(
    Guid Id, Guid RestaurantId, PendingKind Kind, Guid TargetId, string Label, DateTimeOffset At)
{
    public PendingOrder? Order { get; init; }
    public int? Guests { get; init; }

    /// <summary>Where the order was when it was changed here.</summary>
    public OrderStatus From { get; init; }

    public OrderStatus To { get; init; }

    /// <summary>The person has seen that the order changed elsewhere and wants this anyway.</summary>
    public bool Forced { get; init; }

    public PendingConflict? Conflict { get; init; }

    /// <summary>Whether insisting can work. What is cancelled or paid cannot be taken back.</summary>
    public bool CanInsist() => Conflict?.Kind switch
    {
        ConflictKind.OrderRecalled or ConflictKind.Refused => true,
        ConflictKind.DishesGone => Conflict.GoneLines!.Count < Order!.Lines.Count,
        _ => false,
    };
}
