using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.Analytics;

// Product analytics read the order items straight from the jsonb column, so these
// tests pin the SQL to the keys EF Core actually writes there.
public sealed class ProductRevenueTests : IntegrationTestBase
{
    public ProductRevenueTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task ProductPerformance_ReportsRevenueFromOrderItems()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var restaurantId = await CreateOrderAsync(owner);

        var from = DateTimeOffset.UtcNow.AddHours(-1);
        var to   = DateTimeOffset.UtcNow.AddHours(1);
        var expected = (await ExpectedRevenueAsync(restaurantId, from, to))
            .ToDictionary(r => r.ProductId, r => r.Revenue);

        var resp = await owner.GetAsync(
            $"/api/v1/analytics/products/performance?restaurantId={restaurantId}" +
            $"&from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        var actual = body.GetProperty("data").EnumerateArray().ToDictionary(
            p => p.GetProperty("productId").GetGuid(),
            p => p.GetProperty("revenue").GetDecimal());

        actual.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task Dashboard_TopProductsCarryRevenue()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var restaurantId = await CreateOrderAsync(owner);

        var todayStart = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero);
        var expected = (await ExpectedRevenueAsync(restaurantId, todayStart, todayStart.AddDays(1)))
            .GroupBy(r => r.Name)
            .Select(g => g.Sum(r => r.Revenue))
            .OrderDescending()
            .Take(5)
            .ToList();

        var today = DateOnly.FromDateTime(todayStart.UtcDateTime).ToString("yyyy-MM-dd");
        var resp = await owner.GetAsync(
            $"/api/v1/analytics/dashboard?restaurantId={restaurantId}&date={today}");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        var revenues = body.GetProperty("data").GetProperty("topProducts").EnumerateArray()
            .Select(p => p.GetProperty("revenue").GetDecimal())
            .ToList();

        revenues.Should().NotBeEmpty();
        revenues.Should().BeEquivalentTo(expected);
    }

    private async Task<Guid> CreateOrderAsync(HttpClient owner)
    {
        Guid restaurantId, tableId;
        List<Guid> productIds;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var restaurant = await db.Restaurants.IgnoreQueryFilters().FirstAsync();
            restaurantId = restaurant.Id;
            tableId = (await db.Tables.IgnoreQueryFilters()
                .FirstAsync(t => t.RestaurantId == restaurantId && t.Status == TableStatus.Free)).Id;
            productIds = await db.Products.IgnoreQueryFilters()
                .Where(p => p.RestaurantId == restaurantId && p.IsAvailable && p.OptionGroups.Count == 0)
                .Select(p => p.Id)
                .Take(3)
                .ToListAsync();
        }

        var resp = await owner.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            customerId = (Guid?)null,
            items = productIds.Select((productId, i) => new
            {
                productId,
                quantity  = i + 1,
                notes     = (string?)null
            }).ToArray(),
            notes  = (string?)null,
            source = "QR"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.Created);

        return restaurantId;
    }

    // Revenue per product computed through EF Core, over every non-cancelled order of
    // the restaurant in the window, including the ones the demo seeder creates.
    private async Task<List<(Guid ProductId, string Name, decimal Revenue)>> ExpectedRevenueAsync(
        Guid restaurantId, DateTimeOffset from, DateTimeOffset to)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var orders = await db.Orders.IgnoreQueryFilters()
            .Where(o => o.RestaurantId == restaurantId
                     && o.CreatedAt >= from && o.CreatedAt < to
                     && o.Status != OrderStatus.Cancelled)
            .ToListAsync();

        return orders
            .SelectMany(o => o.Items)
            .GroupBy(i => (i.ProductId, i.Name))
            .Select(g => (g.Key.ProductId, g.Key.Name, g.Sum(i => i.UnitPrice.Amount * i.Quantity)))
            .ToList();
    }
}
