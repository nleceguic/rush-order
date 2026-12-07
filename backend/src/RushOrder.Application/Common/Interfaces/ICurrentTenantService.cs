namespace RushOrder.Application.Common.Interfaces;

public interface ICurrentTenantService
{
    Guid? TenantId { get; }
    bool IsAuthenticated { get; }

    /// <summary>
    /// Sets the tenant for the rest of a request that arrived without one, once the request has
    /// proved which tenant it belongs to (a resolved QR code). Every later query, and the database
    /// session variable Row-Level Security reads, then uses it. Throws if a different tenant is
    /// already set.
    /// </summary>
    void BindTenant(Guid tenantId);
}
