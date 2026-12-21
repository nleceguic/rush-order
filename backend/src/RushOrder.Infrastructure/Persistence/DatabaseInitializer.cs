using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals;
using RushOrder.Infrastructure.Persistence.Seeders;
using RushOrder.Infrastructure.Services;
using RushOrder.Infrastructure.Settings;

namespace RushOrder.Infrastructure.Persistence;

public sealed class DatabaseInitializer : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly IQrCodeSettings _qrCodeSettings;
    private readonly DemoOptions _demo;
    private readonly DemoMode _demoMode;
    private readonly ILogger<DatabaseInitializer> _logger;
    private readonly OwnerDatabase _owner;

    // The demo staff share one password and the restaurant is meant to be shown to strangers, so a
    // guessable one would hand anyone the owner's screens.
    private const int MinDemoPasswordLength = 12;

    public DatabaseInitializer(
        IServiceScopeFactory scopeFactory,
        IHostEnvironment environment,
        IConfiguration configuration,
        IQrCodeSettings qrCodeSettings,
        IOptions<DemoOptions> demo,
        DemoMode demoMode,
        ILogger<DatabaseInitializer> logger,
        OwnerDatabase owner)
    {
        _scopeFactory = scopeFactory;
        _environment = environment;
        _configuration = configuration;
        _qrCodeSettings = qrCodeSettings;
        _demo = demo.Value;
        _demoMode = demoMode;
        _logger = logger;
        _owner = owner;
    }

    /// <summary>
    /// The demo staff's password: a known one in development, the deployment's own elsewhere.
    /// </summary>
    internal static string DemoStaffPassword(IHostEnvironment environment, IConfiguration configuration)
    {
        if (environment.IsDevelopment()) return DatabaseSeeder.DevelopmentStaffPassword;

        var password = configuration["Seed:DemoStaffPassword"];
        if (string.IsNullOrWhiteSpace(password) || password.Length < MinDemoPasswordLength)
            throw new InvalidOperationException(
                $"The demo restaurant is seeded, so Seed:DemoStaffPassword needs at least {MinDemoPasswordLength} characters.");
        return password;
    }

    /// <summary>The platform administrator's address outside development, where it has no default.</summary>
    internal static string AdminEmail(IConfiguration configuration)
    {
        var email = configuration["Seed:AdminEmail"];
        try
        {
            return new Domain.ValueObjects.Email(email ?? string.Empty).Value;
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException(
                "Seed:AdminEmail must be the platform administrator's email address, on a domain this deployment owns: "
                + "a password reset for that account is sent there.");
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Database initialization starting (environment: {Env})", _environment.EnvironmentName);

        await using var scope = _scopeFactory.CreateAsyncScope();
        // As the owner: the application role may not change the schema, and seeding writes the rows
        // of several tenants.
        await using var ctx = _owner.CreateContext(scope.ServiceProvider);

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

            await _owner.SetAppRolePasswordAsync(ctx, cancellationToken);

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
                await seeder.SeedProductionDataAsync(ctx, AdminEmail(_configuration), cancellationToken);
                _logger.LogInformation("Production seed complete");

                if (_demo.Enabled || _configuration.GetValue<bool>("Seed:DemoTenant"))
                {
                    await seeder.SeedDemoTenantAsync(ctx, DemoStaffPassword(_environment, _configuration), cancellationToken);
                    _logger.LogInformation("Demo tenant seed complete");
                }
            }

            if (_demo.Enabled)
            {
                await DatabaseSeeder.PreparePublicDemoAsync(ctx, cancellationToken);
                await DatabaseSeeder.EnsurePublicDemoTerminalAsync(ctx, _demo.TerminalToken!, cancellationToken);
                var demoTenant = await DatabaseSeeder.FindDemoTenantIdAsync(ctx, cancellationToken)
                    ?? throw new InvalidOperationException("Demo:Enabled is on but the demo restaurant was not seeded.");
                _demoMode.SetTenant(demoTenant);
                // Warning so it survives the production log filter: it is how the logs say this is the demo.
                _logger.LogWarning("Demo mode on: tenant {TenantId}, terminal {Terminal}",
                    demoTenant, DatabaseSeeder.PublicDemoTerminalName);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database initialization failed");
            throw;  // Prevent the app from starting with a broken database
        }
        finally
        {
            // The owner is done until the next start: its pooled connections should not idle on.
            if (ctx.Database.GetDbConnection() is Npgsql.NpgsqlConnection ownerConnection)
                Npgsql.NpgsqlConnection.ClearPool(ownerConnection);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
