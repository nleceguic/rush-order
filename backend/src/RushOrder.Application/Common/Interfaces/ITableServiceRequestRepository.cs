using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Common.Interfaces;

public interface ITableServiceRequestRepository : IRepository<TableServiceRequest>
{
    /// <summary>
    /// The request of this type still open at the table, tracked for update. Filters by tenant
    /// explicitly so it also works where no tenant is bound to the request, such as a payment
    /// confirmed by the Stripe webhook.
    /// </summary>
    Task<TableServiceRequest?> GetOpenByTableAsync(
        Guid tenantId,
        Guid tableId,
        TableServiceRequestType type,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TableServiceRequest>> GetOpenByRestaurantAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default);
}
