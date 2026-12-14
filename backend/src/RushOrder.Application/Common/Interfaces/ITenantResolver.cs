namespace RushOrder.Application.Common.Interfaces;

/// <summary>
/// Which tenant a request belongs to, when the only proof is a row Row-Level Security hides until
/// the tenant is known. The caller binds the tenant it gets (<see cref="ICurrentTenantService.BindTenant"/>)
/// and reads everything else under Row-Level Security. Null when nothing matches.
/// </summary>
public interface ITenantResolver
{
    Task<Guid?> ByUserEmailAsync(string email, CancellationToken cancellationToken = default);
    Task<Guid?> ByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Guid?> ByProviderPaymentIdAsync(string providerPaymentId, CancellationToken cancellationToken = default);
    Task<Guid?> ByRestaurantIdAsync(Guid restaurantId, CancellationToken cancellationToken = default);
    Task<Guid?> ByCustomerIdAsync(Guid customerId, CancellationToken cancellationToken = default);
}
