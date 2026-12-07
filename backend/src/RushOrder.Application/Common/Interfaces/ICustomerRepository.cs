using RushOrder.Domain.Entities;

namespace RushOrder.Application.Common.Interfaces;

public interface ICustomerRepository : IRepository<Customer>
{
    Task<Customer?> GetByDeviceFingerprintAsync(string deviceFingerprint, CancellationToken cancellationToken = default);
    Task<Customer?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Looks up a customer across tenants, for flows without a tenant claim (payments, Stripe webhook).</summary>
    Task<Customer?> GetByIdPublicAsync(Guid id, CancellationToken cancellationToken = default);

    // Sign-up and sign-in run before the customer has a token, so the tenant is
    // passed in explicitly instead of coming from the request.
    Task<Customer?> GetAccountByEmailAsync(Guid tenantId, string email, CancellationToken cancellationToken = default);
    Task<Customer?> GetByDeviceFingerprintInTenantAsync(Guid tenantId, string deviceFingerprint, CancellationToken cancellationToken = default);
}
