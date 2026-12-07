namespace RushOrder.Application.Common.Interfaces;

public record TerminalReference(Guid TenantId, Guid RestaurantId, Guid TerminalId);

/// <summary>
/// Finds the paired, unrevoked terminal a raw terminal token belongs to. Like the QR lookup, it is
/// a lookup a request without a tenant may make; its result binds the tenant for the rest of it.
/// </summary>
public interface ITerminalResolver
{
    Task<TerminalReference?> ResolveAsync(string rawToken, CancellationToken cancellationToken = default);
}
