using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;
using RushOrder.Infrastructure.Services;

namespace RushOrder.API.IntegrationTests.Kitchen;

public sealed class KitchenLoadMonitorTests : IntegrationTestBase
{
    public KitchenLoadMonitorTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task Recompute_CountsTheEstimateFromWhenTheOrderWasPlaced()
    {
        Guid tableId, productId;
        int prepMinutes;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.IgnoreQueryFilters()
                .Where(p => p.IsAvailable && p.OptionGroups.Count == 0)
                .OrderByDescending(p => p.PreparationMinutes)
                .FirstAsync();
            productId = product.Id;
            prepMinutes = product.PreparationMinutes;
            tableId = (await db.Tables.IgnoreQueryFilters()
                .FirstAsync(t => t.RestaurantId == product.RestaurantId && t.Status == TableStatus.Free)).Id;
        }

        var waiter = await Auth.GetWaiterClientAsync();
        var response = await waiter.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            customerId = (Guid?)null,
            items = new[] { new { productId, quantity = 1, notes = (string?)null } },
            notes = (string?)null,
            source = "Manual"
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var orderId = (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("orderId").GetGuid();

        var kitchen = await Auth.GetKitchenClientAsync();
        var confirmed = await kitchen.PatchAsJsonAsync(
            $"/api/v1/orders/{orderId}/status", new { status = "Confirmed", note = (string?)null });
        confirmed.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Ten minutes into the wait, the estimate still points at the same time, not ten minutes later.
        DateTimeOffset placedAt;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE orders SET "CreatedAt" = "CreatedAt" - interval '10 minutes' WHERE "Id" = {orderId}""");
            placedAt = (await db.Orders.IgnoreQueryFilters().AsNoTracking().FirstAsync(o => o.Id == orderId)).CreatedAt;
        }

        var monitor = Factory.Services.GetServices<IHostedService>().OfType<KitchenLoadMonitorService>().Single();
        await monitor.RecomputeEtasAsync(CancellationToken.None);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var order = await db.Orders.IgnoreQueryFilters().AsNoTracking().FirstAsync(o => o.Id == orderId);
            order.EstimatedReadyAt.Should().BeCloseTo(placedAt.AddMinutes(prepMinutes), TimeSpan.FromSeconds(1));
        }
    }
}
