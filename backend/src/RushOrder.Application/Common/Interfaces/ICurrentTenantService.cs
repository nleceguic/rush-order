namespace RushOrder.Application.Common.Interfaces;

public interface ICurrentTenantService
{
    Guid? TenantId { get; }
    bool IsAuthenticated { get; }
    bool IsQrSession { get; }
    Guid? QrSessionTableId { get; }

    /// <summary>
    /// Binds this scope to a tenant resolved from a resource (QR code, table, order…)
    /// when the caller carries no tenant claim — guests, webhooks, background jobs.
    /// Returns false if the scope is already bound to a different tenant, so a token
    /// issued for tenant A can never act on tenant B's data.
    /// </summary>
    bool TryUseTenant(Guid tenantId);
}
