using System.Data.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace RushOrder.Infrastructure.Persistence;

/// <summary>
/// The two PostgreSQL identities the app uses.
/// <list type="bullet">
/// <item><c>Database:ConnectionString</c> — the application role. It does not own the
/// tables and has no BYPASSRLS, so every query is subject to the <c>tenant_isolation</c>
/// policies and only sees rows of <c>app.current_tenant_id</c>.</item>
/// <item><c>Database:SystemConnectionString</c> — the owner role. Owners bypass RLS, so it
/// is reserved for migrations, seeding and the few explicitly cross-tenant reads
/// (<see cref="TenantResolver"/>, admin metrics, background-job enumeration).</item>
/// </list>
/// </summary>
public static class DatabaseConnections
{
    public const string TenantSetting = "app.current_tenant_id";

    public static string Tenant(IConfiguration configuration)
        => configuration["Database:ConnectionString"]
           ?? throw new InvalidOperationException("Database:ConnectionString is not configured.");

    /// <summary>Falls back to the tenant connection when no system connection is configured
    /// (RLS is then not enforced — <see cref="DatabaseInitializer"/> logs a warning).</summary>
    public static string System(IConfiguration configuration)
    {
        var system = configuration["Database:SystemConnectionString"];
        return string.IsNullOrWhiteSpace(system) ? Tenant(configuration) : system;
    }

    /// <summary>
    /// Builds the command that binds a connection to a tenant. An empty value maps to
    /// NULL in the policies (<c>NULLIF(..., '')</c>), which matches no rows.
    /// </summary>
    public static DbCommand CreateSetTenantCommand(DbConnection connection, DbTransaction? transaction, Guid? tenantId)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT set_config('{TenantSetting}', @tenant_id, false)";

        var parameter = command.CreateParameter();
        parameter.ParameterName = "tenant_id";
        parameter.Value = tenantId?.ToString() ?? string.Empty;
        command.Parameters.Add(parameter);

        return command;
    }
}

/// <summary>Opens raw Npgsql connections for the Dapper repositories.</summary>
public sealed class DbConnectionFactory
{
    private readonly IConfiguration _configuration;

    public DbConnectionFactory(IConfiguration configuration) => _configuration = configuration;

    /// <summary>Application-role connection bound to <paramref name="tenantId"/>.</summary>
    public async Task<NpgsqlConnection> OpenTenantConnectionAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var connection = new NpgsqlConnection(DatabaseConnections.Tenant(_configuration));
        await connection.OpenAsync(cancellationToken);

        await using var setTenant = DatabaseConnections.CreateSetTenantCommand(connection, null, tenantId);
        await setTenant.ExecuteNonQueryAsync(cancellationToken);

        return connection;
    }

    /// <summary>Owner-role connection that bypasses RLS. Cross-tenant reads only.</summary>
    public async Task<NpgsqlConnection> OpenSystemConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = new NpgsqlConnection(DatabaseConnections.System(_configuration));
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}

/// <summary>
/// Per-scope switch: a scope marked with <see cref="UseSystemConnection"/> before its
/// <see cref="AppDbContext"/> is first resolved gets an owner-role context that bypasses
/// RLS. Domain-event handlers resolved in that scope share the same context.
/// </summary>
public sealed class DatabaseRole
{
    public bool IsSystem { get; private set; }

    public void UseSystemConnection() => IsSystem = true;
}

public static class SystemScope
{
    /// <summary>Creates a DI scope whose <see cref="AppDbContext"/> uses the system connection.</summary>
    public static AsyncServiceScope CreateSystemScope(this IServiceScopeFactory scopeFactory)
    {
        var scope = scopeFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DatabaseRole>().UseSystemConnection();
        return scope;
    }
}

public static class AppDbContextOptions
{
    public static DbContextOptionsBuilder UseNpgsql(DbContextOptionsBuilder builder, string connectionString)
        => builder.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
            npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
            npgsql.CommandTimeout(30);
        });
}
