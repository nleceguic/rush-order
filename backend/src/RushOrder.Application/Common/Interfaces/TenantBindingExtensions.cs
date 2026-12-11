namespace RushOrder.Application.Common.Interfaces;

public static class TenantBindingExtensions
{
    /// <summary>
    /// Binds the scope to a tenant returned by <see cref="ITenantResolver"/>. False when the
    /// resource was not found or belongs to a tenant other than the caller's — handlers treat
    /// both as "not found" so they don't reveal that the resource exists elsewhere.
    /// </summary>
    public static bool TryBind(this ICurrentTenantService currentTenant, Guid? resolvedTenantId)
        => resolvedTenantId is { } tenantId && currentTenant.TryUseTenant(tenantId);
}
