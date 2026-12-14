using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class UserRepository : Repository<User>, IUserRepository
{
    private readonly ITenantResolver _tenants;
    private readonly ICurrentTenantService _currentTenant;

    public UserRepository(AppDbContext context, ITenantResolver tenants, ICurrentTenantService currentTenant) : base(context)
    {
        _tenants = tenants;
        _currentTenant = currentTenant;
    }

    // Signing in, refreshing a session or resetting a password arrive without a tenant, and
    // Row-Level Security hides every user until there is one: the user's own row says which tenant
    // the rest of the request belongs to.
    public async Task<User?> GetActiveByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        if (await _tenants.ByUserEmailAsync(email, cancellationToken) is not { } tenantId) return null;
        _currentTenant.BindTenant(tenantId);
        return await DbSet.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email.Value == email && u.IsActive, cancellationToken);
    }

    public async Task<bool> ExistsAnyWithEmailAsync(string email, CancellationToken cancellationToken = default)
        => await _tenants.ByUserEmailAsync(email, cancellationToken) is not null;

    public async Task<User?> GetByIdIgnoringTenantAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (await _tenants.ByUserIdAsync(id, cancellationToken) is not { } tenantId) return null;
        _currentTenant.BindTenant(tenantId);
        return await DbSet.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<User>> GetActiveWithPinByRestaurantAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .Where(u => u.IsActive && u.PinHash != null && u.RestaurantIds.Contains(restaurantId))
            .ToListAsync(cancellationToken);
}
