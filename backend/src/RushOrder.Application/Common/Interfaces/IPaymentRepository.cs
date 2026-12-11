using RushOrder.Domain.Entities;

namespace RushOrder.Application.Common.Interfaces;

public interface IPaymentRepository : IRepository<Payment>
{
    Task<Payment?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<Payment?> GetByProviderPaymentIdAsync(string providerPaymentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Payments of the table towards any of the given orders, tracked. Filters by tenant explicitly
    /// so the Stripe webhook, which carries no tenant, can settle the bill.
    /// </summary>
    Task<IReadOnlyList<Payment>> GetForBillAsync(
        Guid tenantId,
        Guid tableId,
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Holds the table's bill for the rest of the current transaction, so guests paying at the same
    /// time take their parts one after the other and never the same dish or share twice.
    /// </summary>
    Task LockBillAsync(Guid tableId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The next number in the restaurant's tickets of a year. The series is held for the rest of
    /// the current transaction: a number is only ever taken by a payment that is saved, so the
    /// series has neither gaps nor repeats.
    /// </summary>
    Task<int> TakeNextTicketSequenceAsync(Guid restaurantId, int year, CancellationToken cancellationToken = default);
}
