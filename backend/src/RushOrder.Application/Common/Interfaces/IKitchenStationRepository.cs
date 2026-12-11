using RushOrder.Domain.Entities;

namespace RushOrder.Application.Common.Interfaces;

public interface IKitchenStationRepository : IRepository<KitchenStation>
{
    /// <summary>The restaurant's stations in display order, tracked for update.</summary>
    Task<IReadOnlyList<KitchenStation>> GetByRestaurantAsync(Guid restaurantId, CancellationToken cancellationToken = default);
}
