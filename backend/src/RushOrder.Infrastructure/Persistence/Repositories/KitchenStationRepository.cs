using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class KitchenStationRepository : Repository<KitchenStation>, IKitchenStationRepository
{
    public KitchenStationRepository(AppDbContext context) : base(context) { }

    public async Task<IReadOnlyList<KitchenStation>> GetByRestaurantAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default)
        => await DbSet
            .Where(s => s.RestaurantId == restaurantId)
            .OrderBy(s => s.SortOrder)
            .ThenBy(s => s.Name)
            .ToListAsync(cancellationToken);
}
