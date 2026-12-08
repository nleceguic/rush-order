using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class OrderPushSubscriptionRepository : Repository<OrderPushSubscription>, IOrderPushSubscriptionRepository
{
    public OrderPushSubscriptionRepository(AppDbContext context) : base(context) { }

    public async Task<OrderPushSubscription?> GetAsync(
        Guid orderId,
        string endpoint,
        CancellationToken cancellationToken = default)
        => await DbSet.FirstOrDefaultAsync(s => s.OrderId == orderId && s.Endpoint == endpoint, cancellationToken);
}
