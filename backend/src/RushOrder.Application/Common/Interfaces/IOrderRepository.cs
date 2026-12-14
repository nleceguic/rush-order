using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Common.Interfaces;

public interface IOrderRepository : IRepository<Order>
{
    Task<Order?> GetByOrderNumberAsync(string orderNumber, CancellationToken cancellationToken = default);

    /// <summary>Looks up an order across tenants, for anonymous customer flows (e.g. paying from the PWA).</summary>
    Task<Order?> GetByIdPublicAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The order already placed for a terminal's request, if any. Holds that request for the rest
    /// of the current transaction, so the same one sent twice at once is placed only once.
    /// </summary>
    Task<Order?> FindByClientRequestAsync(Guid tenantId, Guid clientRequestId, CancellationToken cancellationToken = default);
    Task<int> GetNextSequenceNumberAsync(Guid restaurantId, CancellationToken cancellationToken = default);

    /// <summary>A signed-in customer's most recent orders, newest first.</summary>
    Task<IReadOnlyList<Order>> GetRecentByCustomerAsync(Guid customerId, int count, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Order>> GetPagedByRestaurantAsync(
        Guid restaurantId,
        OrderStatus? status,
        DateTimeOffset? dateFrom,
        DateTimeOffset? dateTo,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);
    Task<int> CountByRestaurantAsync(
        Guid restaurantId,
        OrderStatus? status,
        DateTimeOffset? dateFrom,
        DateTimeOffset? dateTo,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Order>> GetActiveByTableAsync(Guid tableId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The table's orders that are not closed yet: unpaid ones, and paid ones the kitchen has not
    /// served. Oldest first, not tracked.
    /// </summary>
    Task<IReadOnlyList<Order>> GetOpenByTableAsync(Guid tableId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the table has an order that is not closed yet, paid or not, counting the changes
    /// about to be saved. Filters by tenant explicitly, like <see cref="HasUnpaidOrdersOnTableAsync"/>.
    /// </summary>
    Task<bool> HasOpenOrdersOnTableAsync(
        Guid tenantId,
        Guid tableId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the table has an order that is neither paid nor cancelled, counting the changes
    /// about to be saved. Filters by tenant explicitly, so it also answers where no tenant is bound
    /// to the request.
    /// </summary>
    Task<bool> HasUnpaidOrdersOnTableAsync(
        Guid tenantId,
        Guid tableId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The table's orders that are neither paid nor cancelled, tracked for update: the bill. Filters
    /// by tenant explicitly so the Stripe webhook, which carries no tenant, can settle it.
    /// </summary>
    Task<IReadOnlyList<Order>> GetUnpaidByTableAsync(
        Guid tenantId,
        Guid tableId,
        CancellationToken cancellationToken = default);
    /// <summary>Every status change of the order, oldest first.</summary>
    Task<IReadOnlyList<OrderStatusHistory>> GetStatusHistoryAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>When each of the orders reached the status it is in.</summary>
    Task<IReadOnlyDictionary<Guid, DateTimeOffset>> GetLastStatusChangesAsync(
        IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Order>> GetKitchenOrdersAsync(Guid restaurantId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Order>> GetActiveByRestaurantAsync(Guid restaurantId, CancellationToken cancellationToken = default);
}
