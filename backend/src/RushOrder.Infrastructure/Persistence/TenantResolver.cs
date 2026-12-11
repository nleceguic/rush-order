using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Infrastructure.Persistence;

public sealed class TenantResolver : ITenantResolver
{
    private readonly IServiceScopeFactory _scopes;

    public TenantResolver(IServiceScopeFactory scopes) => _scopes = scopes;

    public Task<Guid?> FindByTableAsync(Guid tableId, CancellationToken cancellationToken = default)
        => FindAsync(db => db.Tables.IgnoreQueryFilters().Where(t => t.Id == tableId).Select(t => (Guid?)t.TenantId), cancellationToken);

    public Task<Guid?> FindByQrCodeAsync(string qrCode, CancellationToken cancellationToken = default)
        => FindAsync(db => db.Tables.IgnoreQueryFilters().Where(t => t.QrCode == qrCode).Select(t => (Guid?)t.TenantId), cancellationToken);

    public Task<Guid?> FindByOrderAsync(Guid orderId, CancellationToken cancellationToken = default)
        => FindAsync(db => db.Orders.IgnoreQueryFilters().Where(o => o.Id == orderId).Select(o => (Guid?)o.TenantId), cancellationToken);

    public Task<Guid?> FindByRestaurantAsync(Guid restaurantId, CancellationToken cancellationToken = default)
        => FindAsync(db => db.Restaurants.IgnoreQueryFilters().Where(r => r.Id == restaurantId).Select(r => (Guid?)r.TenantId), cancellationToken);

    public Task<Guid?> FindByProviderPaymentIdAsync(string providerPaymentId, CancellationToken cancellationToken = default)
        => FindAsync(db => db.Payments.IgnoreQueryFilters().Where(p => p.ProviderPaymentId == providerPaymentId).Select(p => (Guid?)p.TenantId), cancellationToken);

    public Task<Guid?> FindByUserAsync(Guid userId, CancellationToken cancellationToken = default)
        => FindAsync(db => db.Users.IgnoreQueryFilters().Where(u => u.Id == userId).Select(u => (Guid?)u.TenantId), cancellationToken);

    public Task<Guid?> FindByActiveUserEmailAsync(string email, CancellationToken cancellationToken = default)
        => FindAsync(db => db.Users.IgnoreQueryFilters().Where(u => u.Email.Value == email && u.IsActive).Select(u => (Guid?)u.TenantId), cancellationToken);

    public async Task<bool> AnyUserWithEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        await using var scope = _scopes.CreateSystemScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email.Value == email, cancellationToken);
    }

    public async Task<IReadOnlyList<TenantRestaurant>> GetActiveRestaurantsAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = _scopes.CreateSystemScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Restaurants.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.IsActive)
            .Select(r => new TenantRestaurant(r.Id, r.TenantId))
            .ToListAsync(cancellationToken);
    }

    private async Task<Guid?> FindAsync(
        Func<AppDbContext, IQueryable<Guid?>> query, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateSystemScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await query(db).FirstOrDefaultAsync(cancellationToken);
    }
}
