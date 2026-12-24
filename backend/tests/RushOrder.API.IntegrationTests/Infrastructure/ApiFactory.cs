using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Respawn;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Infrastructure.Persistence;
using RushOrder.Infrastructure.Persistence.Seeders;
using RushOrder.Infrastructure.Push;
using RushOrder.Infrastructure.Services;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace RushOrder.API.IntegrationTests.Infrastructure;

public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("rushorder_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine")
        .Build();

    private Respawner? _respawner;

    public string PostgresConnectionString => _postgres.GetConnectionString();

    public NotificationCapture NotificationCapture => Services.GetRequiredService<NotificationCapture>();

    public CapturingLogSink Logs => Services.GetRequiredService<CapturingLogSink>();

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync());

        _ = CreateClient();

        await using var conn = new NpgsqlConnection(PostgresConnectionString);
        await conn.OpenAsync();

        using (var scope = Services.CreateScope())
        {
            await using var db = CreateOwnerDbContext(scope);
            await db.Database.MigrateAsync();

            // Before seeding: the seed raises domain events, and their handlers query through the
            // API's own connection, which must already be able to log in.
            await OnDatabaseMigratedAsync(conn);

            var seeder = new DatabaseSeeder();
            await seeder.SeedDevelopmentDataAsync(db, CancellationToken.None);
        }

        _respawner = await Respawner.CreateAsync(conn, new RespawnerOptions
        {
            DbAdapter         = DbAdapter.Postgres,
            SchemasToInclude  = ["public"],
            TablesToIgnore    = [new Respawn.Graph.Table("plans")]
        });
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        // UseSetting (not ConfigureAppConfiguration): Program reads these keys while
        // registering services, before ConfigureAppConfiguration callbacks are applied.
        builder.UseSetting("Database:ConnectionString", AppConnectionString);
        builder.UseSetting("Database:MigrationConnectionString", PostgresConnectionString);
        builder.UseSetting("Redis:ConnectionString",    _redis.GetConnectionString());
        builder.UseSetting("Media:Path",                Path.Combine(Path.GetTempPath(), "rushorder-tests-media"));
        builder.UseSetting("DisableRateLimit",          "true");
        builder.UseSetting("Stripe:SecretKey",          "sk_test_dummy");
        builder.UseSetting("Stripe:PublishableKey",     "pk_test_dummy");
        builder.UseSetting("Stripe:WebhookSecret",      TestConstants.StripeWebhookSecret);

        builder.ConfigureServices(services =>
        {
            // Remove DatabaseInitializer — migrations run manually in InitializeAsync
            foreach (var sd in services.Where(d => d.ImplementationType == typeof(DatabaseInitializer)).ToList())
                services.Remove(sd);

            // Replace real notifications with a capturing implementation
            services.AddSingleton<NotificationCapture>();
            var notifDescriptor = services.Single(d => d.ServiceType == typeof(INotificationService));
            services.Remove(notifDescriptor);
            services.AddScoped<INotificationService, CapturingNotificationService>();

            // Replace real Stripe gateway with an in-memory fake
            var stripeDescriptor = services.Single(d => d.ServiceType == typeof(IStripeGateway));
            services.Remove(stripeDescriptor);
            services.AddSingleton<FakeStripeGateway>();
            services.AddSingleton<IStripeGateway>(sp => sp.GetRequiredService<FakeStripeGateway>());

            // Record web pushes instead of reaching a real push service
            foreach (var sd in services.Where(d => d.ServiceType == typeof(IWebPushSender)).ToList())
                services.Remove(sd);
            services.AddSingleton<CapturingWebPushSender>();
            services.AddSingleton<IWebPushSender>(sp => sp.GetRequiredService<CapturingWebPushSender>());

            services.AddSingleton<CapturingLogSink>();
            services.AddSingleton<Serilog.Core.ILogEventSink>(sp => sp.GetRequiredService<CapturingLogSink>());

            // Replace real TOTP service with a fixed-code fake for deterministic MFA tests
            var totpDescriptor = services.SingleOrDefault(d => d.ServiceType == typeof(ITotpService));
            if (totpDescriptor is not null) services.Remove(totpDescriptor);
            services.AddScoped<ITotpService, FixedCodeTotpService>();
        });
    }

    /// <summary>Resets the DB to a clean post-migration state, re-seeds, and clears notification counters.</summary>
    public async Task ResetAsync()
    {
        await using var conn = new NpgsqlConnection(PostgresConnectionString);
        await conn.OpenAsync();
        await _respawner!.ResetAsync(conn);

        // The reseed gives every row a new id, so anything cached from the previous test (the
        // public menu is cached by QR code, which the seed keeps) would point at rows that are gone.
        var flush = await _redis.ExecAsync(["redis-cli", "FLUSHALL"]);
        if (flush.ExitCode != 0)
            throw new InvalidOperationException($"Could not flush Redis between tests: {flush.Stderr}");

        using var scope = Services.CreateScope();
        await using var db = CreateOwnerDbContext(scope);
        var seeder = new DatabaseSeeder();
        await seeder.SeedDevelopmentDataAsync(db, CancellationToken.None);

        NotificationCapture.Reset();
    }

    private const string AppRolePassword = "app_role_test_password";

    /// <summary>
    /// Connection string the API under test uses for every request: rushorder_app, as in production,
    /// so Row-Level Security applies to every test. Migrations, seeding and test setup run as the owner.
    /// </summary>
    protected string AppConnectionString =>
        new NpgsqlConnectionStringBuilder(PostgresConnectionString)
        {
            Username = OwnerDatabase.AppRole,
            Password = AppRolePassword
        }.ConnectionString;

    /// <summary>Runs once, as the database owner, after migrations and before the first seed: lets
    /// the application role sign in, as the API does on every start in production.</summary>
    private static async Task OnDatabaseMigratedAsync(NpgsqlConnection ownerConnection)
    {
        await using var cmd = ownerConnection.CreateCommand();
        cmd.CommandText = $"ALTER ROLE {OwnerDatabase.AppRole} WITH LOGIN PASSWORD '{AppRolePassword}';";
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// A context on the database owner's connection, for migrating, seeding and test setup.
    /// The owner is exempt from Row-Level Security, so tenant-scoped rows are visible regardless
    /// of the API's own connection.
    /// </summary>
    public AppDbContext CreateOwnerDbContext(IServiceScope scope)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(PostgresConnectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName))
            .Options;

        return new AppDbContext(
            options,
            scope.ServiceProvider.GetRequiredService<ICurrentTenantService>(),
            scope.ServiceProvider.GetRequiredService<MediatR.IMediator>(),
            scope.ServiceProvider.GetRequiredService<AfterCommitActions>());
    }

    public new async Task DisposeAsync()
    {
        await _postgres.StopAsync();
        await _redis.StopAsync();
        await base.DisposeAsync();
    }
}
