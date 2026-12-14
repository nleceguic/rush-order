using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Infrastructure.Persistence;

/// <summary>
/// The database owner's connection, for the work the application role may not do: applying
/// migrations, seeding and resetting the demo restaurant. Requests and recurring jobs never use it:
/// they connect as <c>rushorder_app</c>, which Row-Level Security applies to. Where no owner
/// connection is configured, as in local development, the application's own connection does both.
/// </summary>
public sealed class OwnerDatabase
{
    public const string AppRole = "rushorder_app";

    public OwnerDatabase(string connectionString, string? appRolePassword)
    {
        ConnectionString = connectionString;
        AppRolePassword = string.IsNullOrWhiteSpace(appRolePassword) ? null : appRolePassword;
    }

    public string ConnectionString { get; }

    /// <summary>The password the application role signs in with, set on every start so rotating it is
    /// changing the configuration and restarting. Null where the application connects as the owner.</summary>
    public string? AppRolePassword { get; }

    public AppDbContext CreateContext(IServiceProvider scope)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString, npgsql =>
            {
                npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
            })
            .Options;
        return new AppDbContext(
            options,
            scope.GetRequiredService<ICurrentTenantService>(),
            scope.GetRequiredService<IMediator>(),
            scope.GetRequiredService<AfterCommitActions>());
    }

    /// <summary>Lets the application role sign in with <see cref="AppRolePassword"/>.</summary>
    public async Task SetAppRolePasswordAsync(AppDbContext ownerContext, CancellationToken ct)
    {
        if (AppRolePassword is null) return;

        // ALTER ROLE takes no parameters; the literal is quoted the way PostgreSQL reads it. A plain
        // command rather than EF's raw SQL, which would read braces in the password as placeholders.
        var literal = "'" + AppRolePassword.Replace("'", "''") + "'";
        var connection = ownerContext.Database.GetDbConnection();
        var opened = connection.State != System.Data.ConnectionState.Open;
        if (opened) await connection.OpenAsync(ct);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"ALTER ROLE {AppRole} WITH LOGIN PASSWORD {literal};";
            await command.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            if (opened) await connection.CloseAsync();
        }
    }
}
