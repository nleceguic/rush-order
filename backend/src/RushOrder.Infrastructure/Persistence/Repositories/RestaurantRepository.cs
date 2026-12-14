using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class RestaurantRepository : Repository<Restaurant>, IRestaurantRepository
{
    private readonly ITenantResolver _tenants;
    private readonly ICurrentTenantService _currentTenant;

    public RestaurantRepository(AppDbContext context, ITenantResolver tenants, ICurrentTenantService currentTenant) : base(context)
    {
        _tenants = tenants;
        _currentTenant = currentTenant;
    }

    // A guest signing up or booking names the restaurant before any tenant is known, and Row-Level
    // Security hides every restaurant until there is one: the restaurant says which tenant it is.
    public async Task<Restaurant?> GetByIdPublicAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (_currentTenant.TenantId is null)
        {
            if (await _tenants.ByRestaurantIdAsync(id, cancellationToken) is not { } tenantId) return null;
            _currentTenant.BindTenant(tenantId);
        }
        return await DbSet.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
    }
}
