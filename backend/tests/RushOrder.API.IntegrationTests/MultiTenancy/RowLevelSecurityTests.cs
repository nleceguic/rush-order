using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.MultiTenancy;

/// <summary>
/// Isolation in the database itself, below EF Core: the API's own connection, as rushorder_app,
/// asked for every row with the query filters switched off, still gets only its tenant's.
/// </summary>
public sealed class RowLevelSecurityTests : IntegrationTestBase
{
    public RowLevelSecurityTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task TheApplicationRole_IsNotTheOwner_AndCannotBypassRowLevelSecurity()
    {
        await using var conn = new NpgsqlConnection(AppConnectionString());
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT current_user, rolsuper, rolbypassrls FROM pg_roles WHERE rolname = current_user";
        await using var reader = await cmd.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue();

        (reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2)).Should().Be(("rushorder_app", false, false));
    }

    [Fact]
    public async Task BoundToOneTenant_ReadsWithoutQueryFilters_SeeOnlyThatTenantsRows()
    {
        var (tenantA, tenantB) = await TwoTenantsWithOrdersAsync();

        await AsTenantAsync(tenantA, async db =>
        {
            (await db.Orders.IgnoreQueryFilters().Select(o => o.TenantId).Distinct().ToListAsync())
                .Should().Equal([tenantA]);
            (await db.Restaurants.IgnoreQueryFilters().Select(r => r.TenantId).Distinct().ToListAsync())
                .Should().Equal([tenantA]);
            (await db.Users.IgnoreQueryFilters().Select(u => u.TenantId).Distinct().ToListAsync())
                .Should().Equal([tenantA]);
            (await db.Database.SqlQuery<Guid>($"""SELECT "TenantId" AS "Value" FROM tables""").Distinct().ToListAsync())
                .Should().Equal([tenantA], "raw SQL goes through the same policy");
        });

        await AsTenantAsync(tenantB, async db =>
            (await db.Orders.IgnoreQueryFilters().Select(o => o.TenantId).Distinct().ToListAsync())
                .Should().Equal([tenantB]));
    }

    [Fact]
    public async Task WithoutATenant_TheApplicationRoleSeesNoTenantRows()
    {
        await TwoTenantsWithOrdersAsync();

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        (await db.Orders.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        (await db.Users.IgnoreQueryFilters().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task BoundToOneTenant_CannotWriteAnotherTenantsRows()
    {
        var (tenantA, tenantB) = await TwoTenantsWithOrdersAsync();
        Guid restaurantB;
        using (var scope = Factory.Services.CreateScope())
            restaurantB = (await Factory.CreateOwnerDbContext(scope).Restaurants.IgnoreQueryFilters()
                .FirstAsync(r => r.TenantId == tenantB)).Id;

        var write = () => AsTenantAsync(tenantA, async db =>
        {
            db.Tables.Add(Table.Create(tenantB, restaurantB, "Mesa intrusa", 2));
            await db.SaveChangesAsync();
        });

        (await write.Should().ThrowAsync<DbUpdateException>())
            .WithInnerException<PostgresException>()
            .Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege, "the policy refuses a row of another tenant");
    }

    private string AppConnectionString()
    {
        using var scope = Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetConnectionString()!;
    }

    // The API's own context, as a request bound to the tenant would have it.
    private async Task AsTenantAsync(Guid tenantId, Func<AppDbContext, Task> work)
    {
        using var scope = Factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ICurrentTenantService>().BindTenant(tenantId);
        await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    // The seeded demo restaurant has orders; a second tenant, signed up through the API, gets one.
    private async Task<(Guid TenantA, Guid TenantB)> TwoTenantsWithOrdersAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var response = await Factory.CreateClient().PostAsJsonAsync("/api/v1/onboarding/register", new
        {
            businessName = $"Tenant B {suffix}",
            ownerEmail = $"owner-b-{suffix}@test.com",
            ownerPassword = "TenantB1234!",
            ownerFirstName = "Owner",
            ownerLastName = "B",
            phone = "+34 91 000 0000",
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var restaurantB = Guid.Parse((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("restaurantId").GetString()!);

        using var scope = Factory.Services.CreateScope();
        var owner = Factory.CreateOwnerDbContext(scope);
        var restaurant = await owner.Restaurants.IgnoreQueryFilters().SingleAsync(r => r.Id == restaurantB);
        var table = await owner.Tables.IgnoreQueryFilters().FirstAsync(t => t.RestaurantId == restaurantB);
        var product = await owner.Products.IgnoreQueryFilters().FirstAsync(p => p.RestaurantId == restaurantB);
        var order = Order.Create(restaurant.TenantId, restaurantB, table.Id, 1, OrderSource.Manual, 0.10m, "EUR");
        order.AddItem(product.Id, product.Name, product.Price, 1);
        owner.Orders.Add(order);
        await owner.SaveChangesAsync();

        var tenantA = await owner.Orders.IgnoreQueryFilters()
            .Where(o => o.TenantId != restaurant.TenantId).Select(o => o.TenantId).FirstAsync();
        return (tenantA, restaurant.TenantId);
    }
}
