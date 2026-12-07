using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class TerminalRepository : Repository<Terminal>, ITerminalRepository
{
    public TerminalRepository(AppDbContext context) : base(context) { }

    public async Task<IReadOnlyList<Terminal>> GetByRestaurantAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .Where(t => t.RestaurantId == restaurantId)
            .OrderBy(t => t.CreatedAt)
            .ToListAsync(cancellationToken);
}
