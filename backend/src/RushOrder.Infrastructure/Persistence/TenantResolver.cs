using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Infrastructure.Persistence;

// The resolve_tenant_by_* functions are SECURITY DEFINER: they read as the schema owner, so they find
// the row before any tenant is set, and return its tenant only.
public sealed class TenantResolver : ITenantResolver
{
    private readonly AppDbContext _context;

    public TenantResolver(AppDbContext context) => _context = context;

    public Task<Guid?> ByUserEmailAsync(string email, CancellationToken cancellationToken = default) =>
        _context.Database.SqlQuery<Guid?>($"""SELECT resolve_tenant_by_user_email({email.Trim().ToLowerInvariant()}) AS "Value" """)
            .SingleAsync(cancellationToken);

    public Task<Guid?> ByUserIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _context.Database.SqlQuery<Guid?>($"""SELECT resolve_tenant_by_user_id({userId}) AS "Value" """)
            .SingleAsync(cancellationToken);

    public Task<Guid?> ByProviderPaymentIdAsync(string providerPaymentId, CancellationToken cancellationToken = default) =>
        _context.Database.SqlQuery<Guid?>($"""SELECT resolve_tenant_by_provider_payment_id({providerPaymentId}) AS "Value" """)
            .SingleAsync(cancellationToken);

    public Task<Guid?> ByRestaurantIdAsync(Guid restaurantId, CancellationToken cancellationToken = default) =>
        _context.Database.SqlQuery<Guid?>($"""SELECT resolve_tenant_by_restaurant_id({restaurantId}) AS "Value" """)
            .SingleAsync(cancellationToken);

    public Task<Guid?> ByCustomerIdAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        _context.Database.SqlQuery<Guid?>($"""SELECT resolve_tenant_by_customer_id({customerId}) AS "Value" """)
            .SingleAsync(cancellationToken);
}
