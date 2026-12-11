namespace RushOrder.Application.Common.Interfaces;

/// <summary>
/// The only way application code learns which tenant owns a resource before a tenant
/// is bound to the request. Every method reads with the RLS-bypassing system role and
/// returns identifiers only — never entities — so the caller must still bind the tenant
/// (<see cref="ICurrentTenantService.TryUseTenant"/>) and load data through the normal,
/// tenant-isolated repositories.
/// </summary>
public interface ITenantResolver
{
    Task<Guid?> FindByTableAsync(Guid tableId, CancellationToken cancellationToken = default);
    Task<Guid?> FindByQrCodeAsync(string qrCode, CancellationToken cancellationToken = default);
    Task<Guid?> FindByOrderAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<Guid?> FindByRestaurantAsync(Guid restaurantId, CancellationToken cancellationToken = default);
    Task<Guid?> FindByProviderPaymentIdAsync(string providerPaymentId, CancellationToken cancellationToken = default);
    Task<Guid?> FindByUserAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Guid?> FindByActiveUserEmailAsync(string email, CancellationToken cancellationToken = default);
    Task<bool> AnyUserWithEmailAsync(string email, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TenantRestaurant>> GetActiveRestaurantsAsync(CancellationToken cancellationToken = default);
}

public sealed record TenantRestaurant(Guid RestaurantId, Guid TenantId);
