using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals;
using RushOrder.Infrastructure.Persistence.Seeders;

namespace RushOrder.Infrastructure.Persistence;

public sealed class DatabaseInitializer : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly IQrCodeSettings _qrCodeSettings;
    private readonly ILogger<DatabaseInitializer> _logger;

    // The demo staff share one password and the restaurant is meant to be shown to strangers, so a
    // guessable one would hand anyone the owner's screens.
    private const int MinDemoPasswordLength = 12;

    public DatabaseInitializer(
        IServiceScopeFactory scopeFactory,
        IHostEnvironment environment,
        IConfiguration configuration,
        IQrCodeSettings qrCodeSettings,
        ILogger<DatabaseInitializer> logger)
    {
        _scopeFactory = scopeFactory;
        _environment = environment;
        _configuration = configuration;
        _qrCodeSettings = qrCodeSettings;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Database initialization starting (environment: {Env})", _environment.EnvironmentName);

        await using var scope = _scopeFactory.CreateAsyncScope();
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

            // Seed based on environment
            var seeder = new DatabaseSeeder(_qrCodeSettings.BaseUrl);

            if (_environment.IsDevelopment())
            {
                _logger.LogInformation("Seeding development data");
                await seeder.SeedDevelopmentDataAsync(ctx, cancellationToken);
                _logger.LogInformation("Development seed complete");
                // Warning so it survives the default log filter: it is the one line a developer
                // needs to sign in on a terminal, and it is only ever written in Development.
                _logger.LogWarning(
                    "Development only. Demo terminal {TerminalName}: send header {Header}: {TerminalToken} (staff PIN {Pin})",
                    DatabaseSeeder.DemoTerminalName, TerminalToken.HeaderName,
                    DatabaseSeeder.DemoTerminalToken, DatabaseSeeder.DemoStaffPin);
            }
            else
            {
                _logger.LogInformation("Seeding production baseline data");
                await seeder.SeedProductionDataAsync(ctx, cancellationToken);
                _logger.LogInformation("Production seed complete");

                if (_configuration.GetValue<bool>("Seed:DemoTenant"))
                {
                    var password = _configuration["Seed:DemoStaffPassword"];
                    if (string.IsNullOrWhiteSpace(password) || password.Length < MinDemoPasswordLength)
                        throw new InvalidOperationException(
                            $"Seed:DemoTenant is on, so Seed:DemoStaffPassword needs at least {MinDemoPasswordLength} characters.");

                    await seeder.SeedDemoTenantAsync(ctx, password, cancellationToken);
                    _logger.LogInformation("Demo tenant seed complete");
                }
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
