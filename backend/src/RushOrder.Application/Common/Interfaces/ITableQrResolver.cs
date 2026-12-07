namespace RushOrder.Application.Common.Interfaces;

public record QrTableReference(Guid TenantId, Guid RestaurantId, Guid TableId);

/// <summary>
/// Finds which tenant, restaurant and table a QR code belongs to. It is the only lookup a request
/// without a tenant may make: its result is what binds the tenant for the rest of the request.
/// </summary>
public interface ITableQrResolver
{
    Task<QrTableReference?> ResolveAsync(string qrCode, CancellationToken cancellationToken = default);
}
