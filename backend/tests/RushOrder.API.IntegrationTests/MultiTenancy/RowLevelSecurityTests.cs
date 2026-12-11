using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Entities;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.MultiTenancy;

/// <summary>
/// Proves isolation at the database, independently of EF Core: every query here is raw
/// SQL on the connection the API itself uses (<see cref="DbConnectionFactory"/>), so the
/// global query filters play no part.
/// </summary>
public sealed class RowLevelSecurityTests : IntegrationTestBase
{
    public RowLevelSecurityTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task AppLogin_IsNeitherSuperuserNorBypassRls()
    {
        await using var conn = new NpgsqlConnection(Factory.AppConnectionString);

        var role = await conn.QuerySingleAsync<(bool Super, bool Bypass)>(
            "SELECT rolsuper, rolbypassrls FROM pg_roles WHERE rolname = current_user");

        role.Super.Should().BeFalse();
        role.Bypass.Should().BeFalse();
    }

    [Fact]
    public async Task EveryTenantScopedTable_HasRlsEnabledAndIsolationPolicy()
    {
        await using var conn = new NpgsqlConnection(Factory.PostgresConnectionString);

        // Any table with a TenantId column, except billing tables that are platform-owned
        // and read across tenants by webhooks and the admin panel by design.
        var unprotected = await conn.QueryAsync<string>("""
            SELECT c.table_name
            FROM information_schema.columns c
            JOIN pg_class t ON t.relname = c.table_name
                           AND t.relnamespace = 'public'::regnamespace
            WHERE c.table_schema = 'public'
              AND c.column_name = 'TenantId'
              AND c.table_name NOT IN ('subscriptions')
              AND (NOT t.relrowsecurity
                   OR NOT EXISTS (SELECT 1 FROM pg_policies p
                                  WHERE p.schemaname = 'public' AND p.tablename = c.table_name
                                    AND p.policyname = 'tenant_isolation'))
            """);

        unprotected.Should().BeEmpty("a new tenant-scoped table must come with its RLS policy");
    }

    [Fact]
    public async Task UnboundConnection_SeesNoRows()
    {
        await using var conn = new NpgsqlConnection(Factory.AppConnectionString);

        var restaurants = await conn.ExecuteScalarAsync<long>("SELECT count(*) FROM restaurants");
        var orders = await conn.ExecuteScalarAsync<long>("SELECT count(*) FROM orders");

        restaurants.Should().Be(0);
        orders.Should().Be(0);
    }

    [Fact]
    public async Task BoundConnection_SeesOnlyItsTenant()
    {
        var (tenantA, tenantB) = await TwoTenantsAsync();
        var connections = Factory.Services.GetRequiredService<DbConnectionFactory>();

        await using var conn = await connections.OpenTenantConnectionAsync(tenantA);

        var tenants = (await conn.QueryAsync<Guid>("""SELECT DISTINCT "TenantId" FROM restaurants""")).ToList();

        tenants.Should().Equal(tenantA);
        tenants.Should().NotContain(tenantB);
    }

    [Fact]
    public async Task BoundConnection_CannotMoveRowsToAnotherTenant()
    {
        var (tenantA, tenantB) = await TwoTenantsAsync();
        var connections = Factory.Services.GetRequiredService<DbConnectionFactory>();

        await using var conn = await connections.OpenTenantConnectionAsync(tenantA);

        var act = () => conn.ExecuteAsync(
            """UPDATE restaurants SET "TenantId" = @tenantB WHERE "TenantId" = @tenantA""",
            new { tenantA, tenantB });

        // 42501: new row violates row-level security policy (WITH CHECK)
        (await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501");
    }

    [Fact]
    public async Task BoundConnection_CannotUpdateAnotherTenantsRows()
    {
        var (tenantA, tenantB) = await TwoTenantsAsync();
        var connections = Factory.Services.GetRequiredService<DbConnectionFactory>();

        await using var conn = await connections.OpenTenantConnectionAsync(tenantA);

        var affected = await conn.ExecuteAsync(
            """UPDATE restaurants SET "Name" = 'hijacked' WHERE "TenantId" = @tenantB""",
            new { tenantB });

        affected.Should().Be(0, "tenant B's rows are invisible to tenant A, even for UPDATE");
    }

    // Seeds a second tenant with a restaurant next to the demo tenant.
    private async Task<(Guid TenantA, Guid TenantB)> TwoTenantsAsync()
    {
        await using var scope = Factory.CreateSystemScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var tenantA = await db.Restaurants.IgnoreQueryFilters().Select(r => r.TenantId).FirstAsync();

        var plan = await db.Plans.FirstAsync();
        var tenantB = Tenant.Create("Tenant B", $"tenant-b-{Guid.NewGuid():N}", plan.Id);
        db.Tenants.Add(tenantB);
        await db.SaveChangesAsync();

        db.Restaurants.Add(Restaurant.Create(
            tenantB.Id, "Restaurante B", "Calle B 1", "+34 600 000 000",
            "b@test.com", 0.10m, "Europe/Madrid", "EUR"));
        await db.SaveChangesAsync();

        return (tenantA, tenantB.Id);
    }
}
