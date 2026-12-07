using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Terminals;

internal static class TerminalBinding
{
    /// <summary>
    /// Resolves a raw terminal token and binds its tenant for the rest of the request.
    /// An unknown or revoked token, or one from another tenant than a caller already has, is rejected.
    /// </summary>
    public static async Task<TerminalReference> ResolveAndBindAsync(
        string rawToken,
        ITerminalResolver resolver,
        ICurrentTenantService tenant,
        CancellationToken cancellationToken)
    {
        var reference = string.IsNullOrWhiteSpace(rawToken)
            ? null
            : await resolver.ResolveAsync(rawToken, cancellationToken);

        if (reference is null || (tenant.TenantId is { } current && current != reference.TenantId))
            throw new UnauthorizedAccessException("Invalid terminal token.");

        tenant.BindTenant(reference.TenantId);
        return reference;
    }
}
