using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.Application.Common.Interfaces;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;
using RushOrder.Infrastructure.Persistence.Seeders;
using RushOrder.Infrastructure.Services;

namespace RushOrder.API.IntegrationTests.Demo;

/// <summary>The hourly run that keeps the public demo looking like a service in progress.</summary>
public sealed class DemoActivityTests : RlsIntegrationTestBase
{
    private static readonly OrderStatus[] Open =
        [OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Served];

    private static readonly OrderStatus[] Order =
        [OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Served, OrderStatus.Paid];

    public DemoActivityTests(RlsApiFactory factory) : base(factory) { }

    [Fact]
    public async Task AnAfternoonRun_ClosesTheMorningsOrders_FreesTheirTables_AndPlacesRecentOnes()
    {
        var now = DateTimeOffset.UtcNow;
        var seeded = await AsOwnerAsync(db => OpenOrderIdsAsync(db));
        seeded.Should().NotBeEmpty();
        await AgeEverythingAsync(TimeSpan.FromHours(9));

        var outcome = await AsTheJobAsync(db => DemoActivity.RefreshAsync(db, now, run: 16, CancellationToken.None));

        outcome.Closed.Should().Be(seeded.Count);
        outcome.Placed.Should().Be(3);
        await AsOwnerAsync(async db =>
        {
            var tenantId = (await DatabaseSeeder.FindDemoTenantIdAsync(db))!.Value;
            var morning = await db.Orders.IgnoreQueryFilters().Where(o => seeded.Contains(o.Id)).ToListAsync();
            morning.Should().OnlyContain(o => o.Status == OrderStatus.Paid && o.PaidAt != null, "they were served and paid");

            var active = await db.Orders.IgnoreQueryFilters()
                .Where(o => o.TenantId == tenantId && Open.Contains(o.Status)).ToListAsync();
            active.Select(o => o.Status).Should().BeEquivalentTo([OrderStatus.Pending, OrderStatus.Preparing, OrderStatus.Ready]);
            active.Should().OnlyContain(o => o.CreatedAt > now.AddMinutes(-25) && o.CreatedAt < now, "they look placed minutes ago");
            active.Select(o => o.TableId).Should().OnlyHaveUniqueItems();

            var tables = await db.Tables.IgnoreQueryFilters().Where(t => t.TenantId == tenantId).ToListAsync();
            tables.Where(t => t.Status == TableStatus.Occupied).Select(t => t.Id)
                .Should().BeEquivalentTo(active.Select(o => o.TableId), "only the new orders' tables are seated");
            tables.Should().NotContain(t => t.Status == TableStatus.Cleaning);
            (await db.TableServiceRequests.IgnoreQueryFilters()
                    .AnyAsync(r => r.TenantId == tenantId && r.Status != TableServiceRequestStatus.Resolved))
                .Should().BeFalse("the morning's bill request went with its table");
            return 0;
        });
    }

    [Fact]
    public async Task ClosedOrders_LookCookedWithinTheKitchenLimit_NotAnHourLate()
    {
        var now = DateTimeOffset.UtcNow;
        await AsTheJobAsync(db => DemoActivity.RefreshAsync(db, now, run: 16, CancellationToken.None));
        await AgeEverythingAsync(TimeSpan.FromHours(2));

        await AsTheJobAsync(db => DemoActivity.RefreshAsync(db, now, run: 17, CancellationToken.None));

        await AsOwnerAsync(async db =>
        {
            var tenantId = (await DatabaseSeeder.FindDemoTenantIdAsync(db))!.Value;
            var orders = await db.Orders.IgnoreQueryFilters().Where(o => o.TenantId == tenantId).ToListAsync();
            var history = await db.OrderStatusHistories.IgnoreQueryFilters().Where(h => h.TenantId == tenantId).ToListAsync();
            var readyAt = history.Where(h => h.ToStatus == OrderStatus.Ready)
                .GroupBy(h => h.OrderId).ToDictionary(g => g.Key, g => g.Min(h => h.ChangedAt));

            readyAt.Should().NotBeEmpty();
            foreach (var order in orders.Where(o => readyAt.ContainsKey(o.Id)))
                (readyAt[order.Id] - order.CreatedAt).Should().BeLessThanOrEqualTo(TimeSpan.FromMinutes(18),
                    "the kitchen average counts from placed to ready, and the demo's kitchen keeps to its limit");
            foreach (var steps in history.GroupBy(h => h.OrderId))
                steps.OrderBy(h => Array.IndexOf(Order, h.ToStatus)).Select(h => h.ChangedAt)
                    .Should().BeInAscendingOrder("each order's steps keep their order in time");
            history.Should().OnlyContain(h => h.ChangedAt <= now);
            return 0;
        });
    }

    [Fact]
    public async Task RunningAgainAndAgain_NeverPassesTheCap_AndNeverLeavesTheDemoEmpty()
    {
        var now = DateTimeOffset.UtcNow;

        for (var run = 0; run < 6; run++)
        {
            var outcome = await AsTheJobAsync(db => DemoActivity.RefreshAsync(db, now, run, CancellationToken.None));
            outcome.ActiveAfter.Should().BeInRange(1, DemoActivity.MaxActiveOrders);
            (await AsOwnerAsync(db => OpenOrderIdsAsync(db))).Should().HaveCount(outcome.ActiveAfter);
        }

        // Hours later every order is stale: they close and new ones take their place.
        await AgeEverythingAsync(TimeSpan.FromHours(3));
        var later = await AsTheJobAsync(db => DemoActivity.RefreshAsync(db, now, run: 7, CancellationToken.None));

        later.ActiveAfter.Should().Be(2);
        (await AsOwnerAsync(db => OpenOrderIdsAsync(db))).Should().HaveCount(2);
    }

    // As the hourly service runs it: the API's own context, bound to the demo tenant.
    private async Task<T> AsTheJobAsync<T>(Func<AppDbContext, Task<T>> work)
    {
        var tenantId = await AsOwnerAsync(async db => (await DatabaseSeeder.FindDemoTenantIdAsync(db))!.Value);
        using var scope = Factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ICurrentTenantService>().BindTenant(tenantId);
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task<List<Guid>> OpenOrderIdsAsync(AppDbContext db)
    {
        var tenantId = (await DatabaseSeeder.FindDemoTenantIdAsync(db))!.Value;
        return await db.Orders.IgnoreQueryFilters()
            .Where(o => o.TenantId == tenantId && Open.Contains(o.Status)).Select(o => o.Id).ToListAsync();
    }

    // As if the demo had been left alone since the morning.
    private Task AgeEverythingAsync(TimeSpan by) => AsOwnerAsync(async db =>
    {
        var tenantId = (await DatabaseSeeder.FindDemoTenantIdAsync(db))!.Value;
        await db.Orders.IgnoreQueryFilters().Where(o => o.TenantId == tenantId)
            .ExecuteUpdateAsync(o => o.SetProperty(x => x.CreatedAt, x => x.CreatedAt - by));
        await db.Tables.IgnoreQueryFilters().Where(t => t.TenantId == tenantId && t.OccupiedSince != null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.OccupiedSince, x => x.OccupiedSince - by));
        await db.TableServiceRequests.IgnoreQueryFilters().Where(r => r.TenantId == tenantId)
            .ExecuteUpdateAsync(r => r.SetProperty(x => x.CreatedAt, x => x.CreatedAt - by));
        await db.OrderStatusHistories.IgnoreQueryFilters().Where(h => h.TenantId == tenantId)
            .ExecuteUpdateAsync(h => h.SetProperty(x => x.ChangedAt, x => x.ChangedAt - by));
        return 0;
    });
}
