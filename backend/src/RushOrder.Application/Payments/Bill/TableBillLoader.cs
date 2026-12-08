using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Payments.Bill;

public static class TableBillLoader
{
    /// <summary>Reads the table's bill, tracked, so its orders and payments can be changed and saved.</summary>
    public static async Task<TableBill> LoadAsync(
        IOrderRepository orders,
        IPaymentRepository payments,
        Guid tenantId,
        Guid tableId,
        CancellationToken cancellationToken)
    {
        var unpaid = await orders.GetUnpaidByTableAsync(tenantId, tableId, cancellationToken);
        var related = unpaid.Count == 0
            ? []
            : await payments.GetForBillAsync(tenantId, tableId, unpaid.Select(o => o.Id).ToList(), cancellationToken);
        return TableBill.Build(unpaid, related, DateTimeOffset.UtcNow);
    }
}
