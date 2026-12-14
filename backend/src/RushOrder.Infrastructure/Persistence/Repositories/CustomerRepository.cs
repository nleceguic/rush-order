using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class CustomerRepository : Repository<Customer>, ICustomerRepository
{
    private readonly ITenantResolver _tenants;
    private readonly ICurrentTenantService _currentTenant;

    public CustomerRepository(AppDbContext context, ITenantResolver tenants, ICurrentTenantService currentTenant) : base(context)
    {
        _tenants = tenants;
        _currentTenant = currentTenant;
    }

    public async Task<Customer?> GetByDeviceFingerprintAsync(
        string deviceFingerprint,
        CancellationToken cancellationToken = default)
        => await DbSet
            .FirstOrDefaultAsync(c => c.DeviceFingerprint == deviceFingerprint, cancellationToken);

    public async Task<Customer?> GetByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
        => await DbSet
            .FirstOrDefaultAsync(c => c.Email != null && c.Email.Value == email, cancellationToken);

    // Refreshing a guest's session arrives without a tenant: the guest's row says which one it is.
    public async Task<Customer?> GetByIdPublicAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (_currentTenant.TenantId is null)
        {
            if (await _tenants.ByCustomerIdAsync(id, cancellationToken) is not { } tenantId) return null;
            _currentTenant.BindTenant(tenantId);
        }
        return await DbSet.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<Customer?> GetAccountByEmailAsync(
        Guid tenantId,
        string email,
        CancellationToken cancellationToken = default)
    {
        var normalised = email.Trim().ToLowerInvariant();
        return await DbSet.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId
                && c.PasswordHash != null
                && c.Email != null && c.Email.Value == normalised, cancellationToken);
    }

    public async Task<Customer?> GetByDeviceFingerprintInTenantAsync(
        Guid tenantId,
        string deviceFingerprint,
        CancellationToken cancellationToken = default)
        => await DbSet.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.DeviceFingerprint == deviceFingerprint, cancellationToken);
}
