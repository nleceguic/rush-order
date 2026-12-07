using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class CustomerRepository : Repository<Customer>, ICustomerRepository
{
    public CustomerRepository(AppDbContext context) : base(context) { }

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

    public async Task<Customer?> GetByIdPublicAsync(Guid id, CancellationToken cancellationToken = default)
        => await DbSet.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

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
