using Npgsql;

namespace RushOrder.Infrastructure.Persistence;

/// <summary>
/// Makes the login in <c>Database:ConnectionString</c> exist with the configured password
/// and inherit the <c>rushorder_app</c> grants (created by the EnforceRowLevelSecurity
/// migration). Runs on the system connection after migrations.
/// </summary>
public static class AppRoleProvisioner
{
    public const string GroupRole = "rushorder_app";

    public sealed record Result(bool Enforced, string Message);

    public static async Task<Result> EnsureAsync(
        string systemConnectionString, string tenantConnectionString, CancellationToken cancellationToken = default)
    {
        var app = new NpgsqlConnectionStringBuilder(tenantConnectionString);
        var system = new NpgsqlConnectionStringBuilder(systemConnectionString);

        if (string.Equals(app.Username, system.Username, StringComparison.Ordinal))
            return new Result(false,
                $"Database:ConnectionString uses the owner role '{app.Username}': Row-Level Security is NOT enforced. " +
                "Configure Database:SystemConnectionString with the owner and Database:ConnectionString with an application login.");

        await using var connection = new NpgsqlConnection(systemConnectionString);
        await connection.OpenAsync(cancellationToken);

        var exists = await ScalarAsync<bool>(connection,
            "SELECT EXISTS (SELECT FROM pg_roles WHERE rolname = @name)", app.Username!, null, cancellationToken);

        // format(%I, %L) quotes the identifier and the password literal server-side.
        var ddl = exists
            ? "SELECT format('ALTER ROLE %I WITH LOGIN PASSWORD %L', @name, @password)"
            : "SELECT format('CREATE ROLE %I WITH LOGIN PASSWORD %L NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE INHERIT', @name, @password)";
        await ExecuteGeneratedAsync(connection, ddl, app.Username!, app.Password ?? string.Empty, cancellationToken);

        if (app.Username != GroupRole)
            await ExecuteGeneratedAsync(connection,
                $"SELECT format('GRANT {GroupRole} TO %I', @name)", app.Username!, null, cancellationToken);

        var bypasses = await ScalarAsync<bool>(connection,
            "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = @name", app.Username!, null, cancellationToken);

        return bypasses
            ? new Result(false, $"Role '{app.Username}' is SUPERUSER or BYPASSRLS: Row-Level Security is NOT enforced.")
            : new Result(true, $"Application role '{app.Username}' is subject to Row-Level Security.");
    }

    private static async Task ExecuteGeneratedAsync(
        NpgsqlConnection connection, string generator, string name, string? password, CancellationToken cancellationToken)
    {
        var statement = await ScalarAsync<string>(connection, generator, name, password, cancellationToken);
        await using var command = new NpgsqlCommand(statement, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<T> ScalarAsync<T>(
        NpgsqlConnection connection, string sql, string name, string? password, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("name", name);
        if (password is not null) command.Parameters.AddWithValue("password", password);
        return (T)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
