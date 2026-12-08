using RushOrder.Domain.Entities;

namespace RushOrder.Application.Common.Interfaces;

public interface IOrderPushSubscriptionRepository : IRepository<OrderPushSubscription>
{
    /// <summary>The subscription of one browser for one order, tracked for update.</summary>
    Task<OrderPushSubscription?> GetAsync(Guid orderId, string endpoint, CancellationToken cancellationToken = default);
}
