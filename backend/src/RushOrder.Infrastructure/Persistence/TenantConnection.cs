using Npgsql;

namespace RushOrder.Infrastructure.Persistence;

/// <summary>
/// Opens a raw Npgsql connection with the tenant set the way TenantDbCommandInterceptor sets it
/// for EF Core, for code that runs SQL outside the DbContext. Without it Row-Level Security sees
/// no tenant, or whatever value a pooled connection was reset to.
/// </summary>
internal static class TenantConnection
{
    public static async Task<NpgsqlConnection> OpenAsync(
        string connectionString, Guid tenantId, CancellationToken cancellationToken)
    {
        var conn = new NpgsqlConnection(connectionString);
        try
        {
            await conn.OpenAsync(cancellationToken);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT set_config('app.current_tenant_id', @tenant, false)";
            cmd.Parameters.AddWithValue("tenant", tenantId.ToString());
            await cmd.ExecuteNonQueryAsync(cancellationToken);

            return conn;
        }
        catch
        {
            await conn.DisposeAsync();
            throw;
        }
    }
}
