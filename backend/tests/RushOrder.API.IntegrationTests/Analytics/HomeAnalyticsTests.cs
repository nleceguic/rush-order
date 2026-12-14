using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Analytics.Home;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.Analytics;

// The home screen reads straight from SQL through the tenant-scoped connection, so these tests
// pin each query to what EF Core sees in the same database.
public sealed class HomeAnalyticsTests : IntegrationTestBase
{
    private static readonly OrderStatus[] ActiveStatuses =
        [OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Served];

    public HomeAnalyticsTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task Summary_CountsANewOrderStraightAway()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var restaurantId = await RestaurantIdAsync();
        var before = await DataAsync(owner, "summary", restaurantId);

        var order = await PlaceOrderAsync(owner, restaurantId);
        var after = await DataAsync(owner, "summary", restaurantId);

        after.GetProperty("newOrders").GetInt32().Should().Be(before.GetProperty("newOrders").GetInt32() + 1);
        after.GetProperty("activeOrders").GetInt32().Should().Be(before.GetProperty("activeOrders").GetInt32() + 1);
        after.GetProperty("salesToday").GetDecimal().Should().Be(before.GetProperty("salesToday").GetDecimal() + order.Total);
    }

    [Fact]
    public async Task Alerts_TellOfATableTakenForHours_AndLeaveOutWhatOtherBlocksShow()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var restaurantId = await RestaurantIdAsync();
        using (var scope = Factory.Services.CreateScope())
        {
            await using var db = Factory.CreateOwnerDbContext(scope);
            await db.Tables.IgnoreQueryFilters().Where(t => t.Name == "Mesa 4")
                .ExecuteUpdateAsync(t => t.SetProperty(x => x.OccupiedSince, DateTimeOffset.UtcNow.AddMinutes(-135)));
            await db.Orders.IgnoreQueryFilters().Where(o => o.Status == OrderStatus.Pending)
                .ExecuteUpdateAsync(o => o.SetProperty(x => x.CreatedAt, DateTimeOffset.UtcNow.AddMinutes(-30)));
        }

        var alerts = (await DataAsync(owner, "alerts", restaurantId)).EnumerateArray().ToList();

        alerts.Should().ContainSingle();
        alerts[0].GetProperty("type").GetString().Should().Be("long_occupation");
        alerts[0].GetProperty("message").GetString().Should().StartWith("Mesa 4 lleva 13");
    }

    // A table that was cleared and taken again can still hold an earlier party's order the
    // kitchen never finished; the time counts from when the current guests sat down.
    [Fact]
    public async Task Alerts_CountATablesTimeFromItsCurrentGuests_NotFromAnEarlierPartysOrder()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var restaurantId = await RestaurantIdAsync();
        using (var scope = Factory.Services.CreateScope())
        {
            await using var db = Factory.CreateOwnerDbContext(scope);
            var table = await db.Tables.IgnoreQueryFilters().SingleAsync(t => t.Name == "Mesa 4");
            await db.Orders.IgnoreQueryFilters().Where(o => o.TableId == table.Id)
                .ExecuteUpdateAsync(o => o.SetProperty(x => x.CreatedAt, DateTimeOffset.UtcNow.AddMinutes(-600)));
            await db.Tables.IgnoreQueryFilters().Where(t => t.Id == table.Id)
                .ExecuteUpdateAsync(t => t.SetProperty(x => x.OccupiedSince, DateTimeOffset.UtcNow.AddMinutes(-10)));
        }

        var alerts = (await DataAsync(owner, "alerts", restaurantId)).EnumerateArray().ToList();

        alerts.Select(a => a.GetProperty("type").GetString()).Should().NotContain("long_occupation");
    }

    [Fact]
    public async Task Summary_MatchesTheOrdersAndTablesInTheDatabase()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var restaurantId = await RestaurantIdAsync();
        await PlaceOrderAsync(owner, restaurantId);

        var summary = await DataAsync(owner, "summary", restaurantId);

        using var scope = Factory.Services.CreateScope();
        await using var db = Factory.CreateOwnerDbContext(scope);
        var restaurant = await db.Restaurants.IgnoreQueryFilters().SingleAsync(r => r.Id == restaurantId);
        var (todayStart, todayEnd) = RestaurantClock.For(restaurant, DateTimeOffset.UtcNow).TodayRange();
        var orders = await db.Orders.IgnoreQueryFilters().Where(o => o.RestaurantId == restaurantId).ToListAsync();
        var today = orders.Where(o => o.Status != OrderStatus.Cancelled && o.CreatedAt >= todayStart && o.CreatedAt < todayEnd).ToList();
        var tables = await db.Tables.IgnoreQueryFilters().Where(t => t.RestaurantId == restaurantId).ToListAsync();

        summary.GetProperty("salesToday").GetDecimal().Should().Be(today.Sum(o => o.Total.Amount));
        summary.GetProperty("avgTicketToday").GetDecimal()
            .Should().Be(Math.Round(today.Sum(o => o.Total.Amount) / today.Count, 2, MidpointRounding.AwayFromZero));
        summary.GetProperty("activeOrders").GetInt32().Should().Be(orders.Count(o => ActiveStatuses.Contains(o.Status)));
        // A confirmed order has not been sent to the kitchen yet, as on the orders board.
        summary.GetProperty("newOrders").GetInt32()
            .Should().Be(orders.Count(o => o.Status is OrderStatus.Pending or OrderStatus.Confirmed));
        summary.GetProperty("inKitchenOrders").GetInt32()
            .Should().Be(orders.Count(o => o.Status == OrderStatus.Preparing));
        summary.GetProperty("readyOrders").GetInt32().Should().Be(orders.Count(o => o.Status == OrderStatus.Ready));
        summary.GetProperty("tablesTotal").GetInt32().Should().Be(tables.Count);
        summary.GetProperty("tablesOccupied").GetInt32().Should().Be(tables.Count(t => t.Status == TableStatus.Occupied));
        summary.GetProperty("currency").GetString().Should().Be("EUR");
        summary.GetProperty("service").GetString().Should().BeOneOf("Lunch", "Dinner", "Closed");
    }

    [Fact]
    public async Task ActiveOrders_ListTheNewOrderFirst_WithItsTableAndDishes()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var restaurantId = await RestaurantIdAsync();
        var order = await PlaceOrderAsync(owner, restaurantId);

        var board = await DataAsync(owner, "active-orders", restaurantId);

        board.GetProperty("kitchenTargetMinutes").GetInt32().Should().Be(18);
        var first = board.GetProperty("orders")[0];
        first.GetProperty("id").GetGuid().Should().Be(order.Id);
        first.GetProperty("tableName").GetString().Should().Be(order.TableName);
        first.GetProperty("status").GetString().Should().Be("Pending");
        first.GetProperty("isLate").GetBoolean().Should().BeFalse();
        first.GetProperty("items").EnumerateArray()
            .Select(i => (i.GetProperty("name").GetString(), i.GetProperty("quantity").GetInt32()))
            .Should().Equal(order.Items);

        var statuses = board.GetProperty("orders").EnumerateArray().Select(o => o.GetProperty("status").GetString()).ToList();
        statuses.Should().NotContain(["Paid", "Cancelled"]);
    }

    [Fact]
    public async Task KitchenPace_CountsOrdersReadyToday_FromWhenTheyWerePlaced()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var restaurantId = await RestaurantIdAsync();
        var order = await PlaceOrderAsync(owner, restaurantId);
        foreach (var status in new[] { "Confirmed", "Preparing", "Ready" })
        {
            var moved = await owner.PatchAsJsonAsync($"/api/v1/orders/{order.Id}/status", new { status, note = (string?)null });
            moved.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        var pace = await DataAsync(owner, "kitchen-pace", restaurantId);

        using var scope = Factory.Services.CreateScope();
        await using var db = Factory.CreateOwnerDbContext(scope);
        var restaurant = await db.Restaurants.IgnoreQueryFilters().SingleAsync(r => r.Id == restaurantId);
        var (todayStart, todayEnd) = RestaurantClock.For(restaurant, DateTimeOffset.UtcNow).TodayRange();
        var firstReady = await db.OrderStatusHistories.IgnoreQueryFilters()
            .Where(h => h.RestaurantId == restaurantId && h.ToStatus == OrderStatus.Ready)
            .GroupBy(h => h.OrderId)
            .Select(g => new { OrderId = g.Key, ReadyAt = g.Min(h => h.ChangedAt) })
            .ToListAsync();
        var placed = await db.Orders.IgnoreQueryFilters().Where(o => o.RestaurantId == restaurantId)
            .ToDictionaryAsync(o => o.Id, o => o.CreatedAt);
        var minutes = firstReady
            .Where(r => r.ReadyAt >= todayStart && r.ReadyAt < todayEnd)
            .Select(r => (decimal)(r.ReadyAt - placed[r.OrderId]).TotalMinutes)
            .ToList();

        pace.GetProperty("readyToday").GetInt32().Should().Be(minutes.Count).And.BeGreaterThan(0);
        pace.GetProperty("averageMinutesToday").GetDecimal()
            .Should().BeApproximately(Math.Round(minutes.Average(), 1), 0.05m);
        pace.GetProperty("targetMinutes").GetInt32().Should().Be(18);
        pace.GetProperty("overTargetNow").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task LowStock_ListsTrackedProductsAtOrBelowFive_FewestFirst()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var restaurantId = await RestaurantIdAsync();
        Guid fewer, few, plenty;
        using (var scope = Factory.Services.CreateScope())
        {
            await using var db = Factory.CreateOwnerDbContext(scope);
            var products = await db.Products.IgnoreQueryFilters()
                .Where(p => p.RestaurantId == restaurantId).OrderBy(p => p.Name).Take(3).ToListAsync();
            products[0].EnableStockTracking(4);
            // Running out through sales also hides the product; set up that same end state.
            products[1].EnableStockTracking(0);
            products[1].SetAvailability(false);
            products[2].EnableStockTracking(6);
            await db.SaveChangesAsync();
            (few, fewer, plenty) = (products[0].Id, products[1].Id, products[2].Id);
        }

        var lowStock = await DataAsync(owner, "low-stock", restaurantId);

        lowStock.EnumerateArray()
            .Select(p => (p.GetProperty("productId").GetGuid(), p.GetProperty("remaining").GetInt32(), p.GetProperty("isAvailable").GetBoolean()))
            .Should().Equal((fewer, 0, false), (few, 4, true));
        lowStock.EnumerateArray().Should().NotContain(p => p.GetProperty("productId").GetGuid() == plenty);
    }

    [Fact]
    public async Task Forecast_CountsUnitsSoldInEachHourOfTheRestaurantsClock()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var restaurantId = await RestaurantIdAsync();
        await PlaceOrderAsync(owner, restaurantId);

        var forecast = await DataAsync(owner, "forecast", restaurantId);

        using var scope = Factory.Services.CreateScope();
        await using var db = Factory.CreateOwnerDbContext(scope);
        var restaurant = await db.Restaurants.IgnoreQueryFilters().SingleAsync(r => r.Id == restaurantId);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(restaurant.Timezone);
        var (todayStart, todayEnd) = RestaurantClock.For(restaurant, DateTimeOffset.UtcNow).TodayRange();
        var expected = (await db.Orders.IgnoreQueryFilters()
                .Where(o => o.RestaurantId == restaurantId && o.Status != OrderStatus.Cancelled
                         && o.CreatedAt >= todayStart && o.CreatedAt < todayEnd)
                .ToListAsync())
            .GroupBy(o => TimeZoneInfo.ConvertTime(o.CreatedAt, zone).Hour)
            .ToDictionary(g => g.Key, g => g.SelectMany(o => o.Items).Sum(i => i.Quantity));

        var actual = forecast.GetProperty("hours").EnumerateArray()
            .Where(h => h.GetProperty("actual").GetInt32() > 0)
            .ToDictionary(h => h.GetProperty("hour").GetInt32(), h => h.GetProperty("actual").GetInt32());

        actual.Should().BeEquivalentTo(expected);
        forecast.GetProperty("hasForecast").GetBoolean().Should().BeFalse("the forecast job has not run in tests");
    }

    private sealed record PlacedOrder(Guid Id, string TableName, decimal Total, List<(string?, int)> Items);

    private async Task<Guid> RestaurantIdAsync()
    {
        using var scope = Factory.Services.CreateScope();
        await using var db = Factory.CreateOwnerDbContext(scope);
        return (await db.Restaurants.IgnoreQueryFilters().FirstAsync()).Id;
    }

    private async Task<PlacedOrder> PlaceOrderAsync(HttpClient owner, Guid restaurantId)
    {
        Guid tableId;
        string tableName;
        List<(Guid Id, string Name)> products;
        using (var scope = Factory.Services.CreateScope())
        {
            await using var db = Factory.CreateOwnerDbContext(scope);
            var table = await db.Tables.IgnoreQueryFilters().Where(t => t.RestaurantId == restaurantId)
                .OrderBy(t => t.Name).Skip(5).FirstAsync();
            (tableId, tableName) = (table.Id, table.Name);
            products = (await db.Products.IgnoreQueryFilters()
                    .Where(p => p.RestaurantId == restaurantId && p.IsAvailable && p.OptionGroups.Count == 0)
                    .OrderBy(p => p.Name).Take(2).ToListAsync())
                .Select(p => (p.Id, p.Name)).ToList();
        }

        var response = await owner.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            customerId = (Guid?)null,
            items = products.Select((p, i) => new { productId = p.Id, quantity = i + 1, notes = (string?)null }).ToArray(),
            notes = (string?)null,
            source = "QR",
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var orderId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("orderId").GetGuid();

        using var check = Factory.Services.CreateScope();
        await using var orders = Factory.CreateOwnerDbContext(check);
        var total = (await orders.Orders.IgnoreQueryFilters().SingleAsync(o => o.Id == orderId)).Total.Amount;

        return new PlacedOrder(orderId, tableName, total, products.Select((p, i) => ((string?)p.Name, i + 1)).ToList());
    }

    private static async Task<JsonElement> DataAsync(HttpClient client, string path, Guid restaurantId)
    {
        var response = await client.GetAsync($"/api/v1/analytics/home/{path}?restaurantId={restaurantId}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
    }
}
