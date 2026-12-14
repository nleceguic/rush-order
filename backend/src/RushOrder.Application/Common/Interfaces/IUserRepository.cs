using RushOrder.Domain.Entities;

namespace RushOrder.Application.Common.Interfaces;

public interface IUserRepository : IRepository<User>
{
    /// <summary>The active user with this email in any tenant, for signing in; binds the request to
    /// that user's tenant.</summary>
    Task<User?> GetActiveByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Whether any tenant has a user with this email; emails are unique across tenants.</summary>
    Task<bool> ExistsAnyWithEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Looks up a user across all tenants. Only for anonymous flows that identify the
    /// user by a token (refresh, MFA verify, password reset), where no tenant is resolved. Binds the
    /// request to the user's tenant.
    /// </summary>
    Task<User?> GetByIdIgnoringTenantAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Active users of the current tenant assigned to the restaurant who have set a PIN.</summary>
    Task<IReadOnlyList<User>> GetActiveWithPinByRestaurantAsync(Guid restaurantId, CancellationToken cancellationToken = default);
}
