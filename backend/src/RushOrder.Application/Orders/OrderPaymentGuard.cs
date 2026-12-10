using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Payments.Bill;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Orders;

internal static class OrderPaymentGuard
{
    public const string HasPayments = "order.has_payments";

    /// <summary>
    /// Refuses to shrink an order while its bill has money on it, taken or on the way: the payments
    /// would add up to more than what is left to pay. Holds the bill, so nobody starts paying
    /// between this check and the change; needs a transaction.
    /// </summary>
    public static async Task EnsureNoPaymentsAsync(
        Order order, IPaymentRepository payments, CancellationToken cancellationToken)
    {
        await payments.LockBillAsync(order.TableId, cancellationToken);
        var related = await payments.GetForBillAsync(order.TenantId, order.TableId, [order.Id], cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (order.IsPaid || related.Any(p => p.Status == PaymentStatus.Completed || TableBill.IsActiveReservation(p, now)))
            throw new BusinessRuleException("The bill of this order already has payments.", HasPayments);
    }
}
