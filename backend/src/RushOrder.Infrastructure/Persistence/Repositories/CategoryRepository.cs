using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class CategoryRepository : Repository<Category>, ICategoryRepository
{
    public CategoryRepository(AppDbContext context) : base(context) { }

    public async Task<IReadOnlyList<Category>> GetByRestaurantAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .Where(c => c.RestaurantId == restaurantId)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Category>> GetByRestaurantPublicAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default)
        => await DbSet.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(c => c.RestaurantId == restaurantId && !c.IsDeleted && !c.IsHidden)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(cancellationToken);

    public async Task<bool> IsOnPublicMenuAsync(Guid categoryId, CancellationToken cancellationToken = default)
        => await DbSet.AnyAsync(c => c.Id == categoryId && !c.IsHidden, cancellationToken);
}
