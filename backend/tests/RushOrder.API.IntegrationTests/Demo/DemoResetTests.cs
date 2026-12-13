using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Demo;
using RushOrder.Application.Terminals;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.ValueObjects;
using RushOrder.Infrastructure.Persistence.Seeders;

namespace RushOrder.API.IntegrationTests.Demo;

/// <summary>
/// The nightly reset of the public demo, with Row-Level Security on: what visitors did goes away,
/// and what installed apps and printed QR codes rely on stays.
/// </summary>
public sealed class DemoResetTests : RlsIntegrationTestBase
{
    private const string PublicToken = "public-demo-token-0123456789abcdefghijklmnop";

    public DemoResetTests(RlsApiFactory factory) : base(factory) { }

    [Fact]
    public async Task Reset_DeletesWhatVisitorsDid_AndKeepsTheRestaurantAndTheTerminal()
    {
        await AsOwnerAsync(async db => { await DatabaseSeeder.EnsurePublicDemoTerminalAsync(db, PublicToken); return 0; });
        var before = await SnapshotAsync();

        // A visitor's day: an extra order, a renamed dish, a deleted table and a new member of staff.
        await AsOwnerAsync(async db =>
        {
            var table = await db.Tables.IgnoreQueryFilters().FirstAsync(t => t.TenantId == before.TenantId && t.Name == "Mesa 1");
            var product = await db.Products.IgnoreQueryFilters().FirstAsync(p => p.TenantId == before.TenantId);
            var order = Order.Create(before.TenantId, before.RestaurantId, table.Id, 99, OrderSource.QR, 0.10m, "EUR");
            order.AddItem(product.Id, product.Name, product.Price, 3);
            await db.Orders.AddAsync(order);
            product.UpdateDetails("Plato cambiado", null, new Money(1m, "EUR"), 1);
            db.Tables.Remove(await db.Tables.IgnoreQueryFilters().FirstAsync(t => t.TenantId == before.TenantId && t.Name == "Barra 4"));
            await db.Users.AddAsync(User.Create(before.TenantId, "visitor@demo.com", "x", "Visita", "Demo", UserRole.Waiter));
            return await db.SaveChangesAsync();
        });

        await AsOwnerAsync(async db =>
        {
            await new DatabaseSeeder().ResetDemoTenantAsync(db, DatabaseSeeder.DevelopmentStaffPassword,
                [PublicToken, DatabaseSeeder.DemoTerminalToken]);
            return 0;
        });

        var after = await SnapshotAsync();
        after.TenantId.Should().Be(before.TenantId);
        after.RestaurantId.Should().Be(before.RestaurantId);
        after.TerminalIds.Should().BeEquivalentTo(before.TerminalIds);
        after.OrderCount.Should().Be(before.OrderCount);
        after.Users.Should().BeEquivalentTo(before.Users);
        after.TableCount.Should().Be(before.TableCount);
        after.Products.Should().BeEquivalentTo(before.Products);
        after.FixedQrCodes.Should().BeEquivalentTo(DemoTables.Public.Select(t => t.QrCode));

        // Visitors come at any hour: the tenant never expires and the kitchen never closes.
        var (status, opens, closes) = await AsOwnerAsync(async db =>
        {
            var tenant = await db.Tenants.SingleAsync(t => t.Id == before.TenantId);
            var restaurant = await db.Restaurants.IgnoreQueryFilters().SingleAsync(r => r.Id == before.RestaurantId);
            return (tenant.Status, restaurant.Settings.KitchenOpeningTime, restaurant.Settings.KitchenClosingTime);
        });
        status.Should().Be(TenantStatus.Active);
        opens.Should().Be(closes);
    }

    [Fact]
    public async Task AfterAReset_TheStaffSignInWithTheirPin_AndTheFixedQrCodesOpenATable()
    {
        await AsOwnerAsync(async db =>
        {
            await DatabaseSeeder.EnsurePublicDemoTerminalAsync(db, PublicToken);
            await new DatabaseSeeder().ResetDemoTenantAsync(db, DatabaseSeeder.DevelopmentStaffPassword, [PublicToken]);
            return 0;
        });

        var terminal = Factory.CreateClient();
        terminal.DefaultRequestHeaders.Add(TerminalToken.HeaderName, PublicToken);
        var staff = (await terminal.GetFromJsonAsync<JsonElement>("/api/v1/auth/terminal/staff")).GetProperty("data");
        var waiter = staff.EnumerateArray().Single(s => s.GetProperty("role").GetString() == nameof(UserRole.Waiter));

        var login = await terminal.PostAsJsonAsync("/api/v1/auth/pin-login",
            new { userId = waiter.GetProperty("userId").GetGuid(), pin = DatabaseSeeder.DemoStaffPin });
        login.StatusCode.Should().Be(HttpStatusCode.OK);

        foreach (var (_, qrCode) in DemoTables.Public)
            (await Factory.CreateClient().GetAsync($"/api/v1/qr/{qrCode}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ChangingThePublicToken_RevokesThePreviousOne()
    {
        const string newToken = "public-demo-token-new-0123456789abcdefghijk";
        await AsOwnerAsync(async db => { await DatabaseSeeder.EnsurePublicDemoTerminalAsync(db, PublicToken); return 0; });
        await AsOwnerAsync(async db => { await DatabaseSeeder.EnsurePublicDemoTerminalAsync(db, newToken); return 0; });

        (await StaffStatusAsync(PublicToken)).Should().Be(HttpStatusCode.Unauthorized);
        (await StaffStatusAsync(newToken)).Should().Be(HttpStatusCode.OK);

        // Going back to a revoked token is refused rather than silently ignored.
        var goingBack = () => AsOwnerAsync(async db => { await DatabaseSeeder.EnsurePublicDemoTerminalAsync(db, PublicToken); return 0; });
        await goingBack.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task TheDemoPage_IsNotFound_WhenTheDeploymentIsNotADemo() =>
        (await Factory.CreateClient().GetAsync("/api/v1/demo")).StatusCode.Should().Be(HttpStatusCode.NotFound);

    private async Task<HttpStatusCode> StaffStatusAsync(string token)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Add(TerminalToken.HeaderName, token);
        return (await client.GetAsync("/api/v1/auth/terminal/staff")).StatusCode;
    }

    private sealed record Snapshot(
        Guid TenantId, Guid RestaurantId, Guid[] TerminalIds, int OrderCount, string[] Users,
        int TableCount, string[] Products, string[] FixedQrCodes);

    private Task<Snapshot> SnapshotAsync() => AsOwnerAsync(async db =>
    {
        var tenantId = (await DatabaseSeeder.FindDemoTenantIdAsync(db))!.Value;
        var restaurantId = await db.Restaurants.IgnoreQueryFilters().Where(r => r.TenantId == tenantId).Select(r => r.Id).SingleAsync();
        var fixedCodes = DemoTables.Public.Select(t => t.QrCode).ToList();
        return new Snapshot(
            tenantId,
            restaurantId,
            await db.Terminals.IgnoreQueryFilters().Where(t => t.TenantId == tenantId && t.RevokedAt == null).Select(t => t.Id).ToArrayAsync(),
            await db.Orders.IgnoreQueryFilters().CountAsync(o => o.TenantId == tenantId),
            await db.Users.IgnoreQueryFilters().Where(u => u.TenantId == tenantId).Select(u => u.Email.Value).ToArrayAsync(),
            await db.Tables.IgnoreQueryFilters().CountAsync(t => t.TenantId == tenantId),
            await db.Products.IgnoreQueryFilters().Where(p => p.TenantId == tenantId).Select(p => p.Name).ToArrayAsync(),
            await db.Tables.IgnoreQueryFilters().Where(t => t.TenantId == tenantId && fixedCodes.Contains(t.QrCode)).Select(t => t.QrCode).ToArrayAsync());
    });
}
