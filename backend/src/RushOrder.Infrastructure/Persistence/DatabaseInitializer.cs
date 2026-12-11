using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RushOrder.Infrastructure.Persistence.Seeders;

namespace RushOrder.Infrastructure.Persistence;

public sealed class DatabaseInitializer : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<DatabaseInitializer> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Database initialization starting (environment: {Env})", _environment.EnvironmentName);

        // Migrations and seeding run as the owner role: DDL needs it, and the seed
        // spans several tenants.
        await using var scope = _scopeFactory.CreateSystemScope();
        var ctx = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        try
        {
            // Apply any pending EF Core migrations
            var pending = await ctx.Database.GetPendingMigrationsAsync(cancellationToken);
            var pendingList = pending.ToList();

            if (pendingList.Count > 0)
            {
                _logger.LogInformation("Applying {Count} pending migration(s): {Migrations}",
                    pendingList.Count, string.Join(", ", pendingList));
                await ctx.Database.MigrateAsync(cancellationToken);
                _logger.LogInformation("Migrations applied successfully");
            }
            else
            {
                _logger.LogInformation("Database schema is up to date");
            }

            var role = await AppRoleProvisioner.EnsureAsync(
                DatabaseConnections.System(_configuration),
                DatabaseConnections.Tenant(_configuration),
                cancellationToken);
            if (role.Enforced)
                _logger.LogInformation("{Message}", role.Message);
            else
                _logger.LogWarning("{Message}", role.Message);

            // Seed based on environment
            var seeder = new DatabaseSeeder();

            if (_environment.IsDevelopment())
            {
                _logger.LogInformation("Seeding development data");
                await seeder.SeedDevelopmentDataAsync(ctx, cancellationToken);
                _logger.LogInformation("Development seed complete");
            }
            else
            {
                _logger.LogInformation("Seeding production baseline data");
                await seeder.SeedProductionDataAsync(ctx, cancellationToken);
                _logger.LogInformation("Production seed complete");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database initialization failed");
            throw;  // Prevent the app from starting with a broken database
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
