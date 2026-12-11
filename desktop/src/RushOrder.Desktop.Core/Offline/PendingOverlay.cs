using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Tables;

namespace RushOrder.Desktop.Core.Offline;

/// <summary>What the API said, as it will be once the pending changes are sent.</summary>
public static class PendingOverlay
{
    public static OrderBoardDto On(OrderBoardDto board, IReadOnlyList<PendingChange> pending)
    {
        if (pending.Count == 0) return board;
        var orders = board.Orders.ToList();
        foreach (var change in pending)
        {
            switch (change.Kind)
            {
                case PendingKind.PlaceOrder:
                    orders.Add(ToBoard(change));
                    break;
                case PendingKind.ChangeStatus:
                    var index = orders.FindIndex(o => o.Id == change.TargetId);
                    if (index >= 0 && orders[index].Status < change.To)
                        orders[index] = orders[index] with { Status = change.To, StatusChangedAt = change.At, IsUnsent = true };
                    break;
            }
        }
        return board with { Orders = orders };
    }

    public static KitchenDisplayDto On(KitchenDisplayDto display, IReadOnlyList<PendingChange> pending)
    {
        if (pending.Count == 0) return display;
        var tickets = display.Tickets.ToList();
        foreach (var change in pending)
        {
            switch (change.Kind)
            {
                case PendingKind.PlaceOrder:
                    var order = change.Order!;
                    tickets.Add(new KitchenTicketDto(
                        change.Id, "", order.TableName, OrderStatus.Pending, "Manual", order.Notes, change.At,
                        [.. order.Lines.Select(l => new KitchenLineDto(l.Id, l.Name, l.Quantity, l.Notes, l.Options, l.CategoryId))],
                        IsUnsent: true));
                    break;
                case PendingKind.ChangeStatus:
                    var index = tickets.FindIndex(t => t.Id == change.TargetId);
                    if (index < 0 || tickets[index].Status >= change.To) break;
                    if (change.To >= OrderStatus.Ready) tickets.RemoveAt(index);
                    else tickets[index] = tickets[index] with { Status = change.To, IsUnsent = true };
                    break;
            }
        }
        return display with { Tickets = tickets };
    }

    public static IReadOnlyList<FloorPlanTableDto> On(IReadOnlyList<FloorPlanTableDto> plan, IReadOnlyList<PendingChange> pending)
    {
        if (pending.Count == 0) return plan;
        var tables = plan.ToList();
        foreach (var change in pending)
        {
            var tableId = change.Kind == PendingKind.OpenTable ? change.TargetId : change.Order?.TableId;
            var index = tables.FindIndex(t => t.Id == tableId);
            if (index < 0) continue;
            var table = tables[index];
            if (table.Status is "Free" or "Reserved")
                table = table with { Status = "Occupied", GuestCount = change.Guests, OccupiedSince = change.At };
            if (change.Kind == PendingKind.PlaceOrder) table = table with { ActiveOrderCount = table.ActiveOrderCount + 1 };
            tables[index] = table;
        }
        return tables;
    }

    private static BoardOrderDto ToBoard(PendingChange change)
    {
        var order = change.Order!;
        return new BoardOrderDto(
            change.Id, "", order.TableId, order.TableName, null, OrderStatus.Pending, "Manual", order.Notes,
            order.Lines.Sum(l => l.UnitPrice * l.Quantity), "EUR", false, change.At, change.At,
            [.. order.Lines.Select(l => new OrderItemDto(
                l.Id, l.ProductId, l.Name, l.UnitPrice, "EUR", l.Quantity, l.Notes, l.Options, l.UnitPrice * l.Quantity))],
            IsUnsent: true);
    }
}
