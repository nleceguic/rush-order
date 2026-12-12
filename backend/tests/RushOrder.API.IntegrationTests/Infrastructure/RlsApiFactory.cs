using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.Infrastructure;

/// <summary>
/// Factory variant where the API connects as <c>rushorder_app</c>, the non-superuser role created by
/// the AddRowLevelSecurity migration and left without a login by DisableAppRoleLogin. The default
/// factory connects as the database owner, which PostgreSQL exempts from Row-Level Security, so only
/// this variant exercises the tenant policies.
/// Migrations, seeding and test setup still run as the owner.
/// </summary>
public sealed class RlsApiFactory : ApiFactory
{
    public const int TableOrderPermitLimit = 5;

    private const string AppRole = "rushorder_app";
    private const string AppRolePassword = "rls_test_password";

    protected override string AppConnectionString =>
        new NpgsqlConnectionStringBuilder(PostgresConnectionString)
        {
            Username = AppRole,
            Password = AppRolePassword
        }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("QrSession:OrderPermitLimit", TableOrderPermitLimit.ToString());
    }

    protected override async Task OnDatabaseMigratedAsync(NpgsqlConnection ownerConnection)
    {
        await using var cmd = ownerConnection.CreateCommand();
        // The migrations leave the role unable to sign in; this test server lets it, with its own password.
        cmd.CommandText = $"ALTER ROLE {AppRole} LOGIN PASSWORD '{AppRolePassword}';";
        await cmd.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition("IntegrationRls")]
public sealed class RlsIntegrationTestCollection : ICollectionFixture<RlsApiFactory>;

/// <summary>Base for tests that run against the API with Row-Level Security enforced.</summary>
[Collection("IntegrationRls")]
public abstract class RlsIntegrationTestBase : IAsyncLifetime
{
    protected const string SeededQrCode = "DEMOTABLE001";

    protected readonly RlsApiFactory Factory;

    protected RlsIntegrationTestBase(RlsApiFactory factory) => Factory = factory;

    public Task InitializeAsync() => Factory.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>Reads or writes the database as its owner, outside Row-Level Security.</summary>
    protected async Task<T> AsOwnerAsync<T>(Func<AppDbContext, Task<T>> work)
    {
        using var scope = Factory.Services.CreateScope();
        await using var db = Factory.CreateOwnerDbContext(scope);
        return await work(db);
    }

    protected HttpClient ClientWithToken(string token)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
