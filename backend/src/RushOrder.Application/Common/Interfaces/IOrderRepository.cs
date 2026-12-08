using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Common.Interfaces;

public interface IOrderRepository : IRepository<Order>
{
    Task<Order?> GetByOrderNumberAsync(string orderNumber, CancellationToken cancellationToken = default);

    /// <summary>Looks up an order across tenants, for anonymous customer flows (e.g. paying from the PWA).</summary>
    Task<Order?> GetByIdPublicAsync(Guid id, CancellationToken cancellationToken = default);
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
    /// Whether the table has an order other than the given one that is neither paid nor cancelled.
    /// Filters by tenant explicitly, so it also answers where no tenant is bound to the request.
    /// </summary>
    Task<bool> HasUnpaidOrdersOnTableAsync(
        Guid tenantId,
        Guid tableId,
        Guid excludingOrderId,
        CancellationToken cancellationToken = default);
    /// <summary>Every status change of the order, oldest first.</summary>
    Task<IReadOnlyList<OrderStatusHistory>> GetStatusHistoryAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Order>> GetKitchenOrdersAsync(Guid restaurantId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Order>> GetActiveByRestaurantAsync(Guid restaurantId, CancellationToken cancellationToken = default);
}
