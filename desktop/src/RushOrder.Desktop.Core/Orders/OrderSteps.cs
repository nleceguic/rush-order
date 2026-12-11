namespace RushOrder.Desktop.Core.Orders;

/// <summary>An order's way from the table to the pass: one step at a time, as the API wants it.</summary>
public static class OrderSteps
{
    private static readonly OrderStatus[] Path =
        [OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Served];

    /// <summary>The statuses after <paramref name="from"/> up to <paramref name="to"/>.</summary>
    public static IReadOnlyList<OrderStatus> Between(OrderStatus from, OrderStatus to) =>
        [.. Path.Where(s => s > from && s <= to)];
}
