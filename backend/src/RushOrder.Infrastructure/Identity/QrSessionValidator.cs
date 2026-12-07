using RushOrder.Application.Common.Security;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.Infrastructure.Identity;

/// <summary>
/// Confirms that a table session token was issued for the table's current QR code. Runs while the
/// bearer token is being validated, before the request has a tenant-scoped DbContext, so it opens
/// its own connection with the token's tenant set: Row-Level Security still applies.
/// </summary>
public sealed class QrSessionValidator
{
    private readonly string _connectionString;

    public QrSessionValidator(string connectionString) => _connectionString = connectionString;

    public async Task<bool> IsCurrentAsync(Guid tenantId, Guid tableId, string fingerprint, CancellationToken ct)
    {
        await using var conn = await TenantConnection.OpenAsync(_connectionString, tenantId, ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """SELECT "QrCode" FROM tables WHERE "Id" = @table""";
        cmd.Parameters.AddWithValue("table", tableId);

        return await cmd.ExecuteScalarAsync(ct) is string qrCode
            && QrSessionClaims.Fingerprint(qrCode) == fingerprint;
    }
}
