using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class PaymentRepository : Repository<Payment>, IPaymentRepository
{
    private readonly ITenantResolver _tenants;
    private readonly ICurrentTenantService _currentTenant;

    public PaymentRepository(AppDbContext context, ITenantResolver tenants, ICurrentTenantService currentTenant) : base(context)
    {
        _tenants = tenants;
        _currentTenant = currentTenant;
    }

    public async Task<Payment?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .Where(p => p.OrderId == orderId || p.OrderIds.Contains(orderId))
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    // Ignores the tenant filter: provider IDs are globally unique, and the Stripe webhook carries
    // no tenant claim.
    // Stripe's events carry no tenant and Row-Level Security hides every payment until there is one:
    // the payment says which tenant the rest of the request belongs to. A request already bound to
    // another tenant does not see it.
    public async Task<Payment?> GetByProviderPaymentIdAsync(string providerPaymentId, CancellationToken cancellationToken = default)
    {
        if (await _tenants.ByProviderPaymentIdAsync(providerPaymentId, cancellationToken) is not { } tenantId) return null;
        if (_currentTenant.TenantId is { } current && current != tenantId) return null;
        _currentTenant.BindTenant(tenantId);
        return await DbSet
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.ProviderPaymentId == providerPaymentId, cancellationToken);
    }

    public async Task<IReadOnlyList<Payment>> GetForBillAsync(
        Guid tenantId,
        Guid tableId,
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken = default)
    {
        var ids = orderIds.ToArray();
        return await DbSet
            .IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId
                && p.TableId == tableId
                && p.OrderIds.Any(id => ids.Contains(id)))
            .OrderBy(p => p.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> TakeNextTicketSequenceAsync(
        Guid restaurantId, int year, CancellationToken cancellationToken = default)
    {
        if (Context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A ticket can only be numbered inside a transaction.");

        await Context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"tickets:{restaurantId}:{year}"}, 0))",
            cancellationToken);
        var last = await DbSet
            .IgnoreQueryFilters()
            .Where(p => p.TicketRestaurantId == restaurantId && p.TicketYear == year)
            .MaxAsync(p => p.TicketSequence, cancellationToken);
        return (last ?? 0) + 1;
    }

    public async Task LockBillAsync(Guid tableId, CancellationToken cancellationToken = default)
    {
        if (Context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("The bill can only be locked inside a transaction.");

        // A transaction-scoped advisory lock: released on commit or rollback, so it cannot leak.
        await Context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"bill:" + tableId}, 0))",
            cancellationToken);
    }
}
