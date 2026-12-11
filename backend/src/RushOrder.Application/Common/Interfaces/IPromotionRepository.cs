using RushOrder.Domain.Entities;

namespace RushOrder.Application.Common.Interfaces;

public interface IPromotionRepository : IRepository<Promotion>
{
    Task<IReadOnlyList<Promotion>> GetActiveByRestaurantAsync(Guid restaurantId, CancellationToken cancellationToken = default);
}
