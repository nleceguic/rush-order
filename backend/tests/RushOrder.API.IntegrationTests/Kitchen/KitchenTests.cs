using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Enums;

namespace RushOrder.API.IntegrationTests.Kitchen;

/// <summary>The kitchen screen's endpoints with Row-Level Security enforced.</summary>
public sealed class KitchenTests : RlsIntegrationTestBase
{
    public KitchenTests(RlsApiFactory factory) : base(factory) { }

    [Fact]
    public async Task AReadyOrder_LeavesTheQueue_ComesBackWhenRecalled_AndKeepsBothStepsInItsHistory()
    {
        var kitchen = await SignInAsync("kitchen@demo.com");
        var restaurantId = await RestaurantIdAsync();
        var orderId = await PlaceOrderAsync(await SignInAsync("waiter@demo.com"));

        var ticket = Tickets(await DisplayAsync(kitchen, restaurantId)).Single(t => Id(t) == orderId);
        ticket.GetProperty("tableName").GetString().Should().Be("Mesa 1");
        ticket.GetProperty("lines")[0].GetProperty("categoryId").ValueKind.Should().Be(JsonValueKind.String);

        foreach (var status in new[] { "Confirmed", "Preparing", "Ready" })
            (await kitchen.PatchAsJsonAsync($"/api/v1/orders/{orderId}/status", new { status, note = (string?)null }))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var display = await DisplayAsync(kitchen, restaurantId);
        Tickets(display).Should().NotContain(t => Id(t) == orderId);
        var recallable = display.GetProperty("recallable")[0];
        recallable.GetProperty("orderId").GetGuid().Should().Be(orderId);
        recallable.GetProperty("secondsLeft").GetInt32().Should().BeInRange(60, 120);

        (await kitchen.PostAsync($"/api/v1/orders/{orderId}/recall", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        Tickets(await DisplayAsync(kitchen, restaurantId)).Should().Contain(t => Id(t) == orderId);
        var history = await AsOwnerAsync(db => db.OrderStatusHistories.IgnoreQueryFilters()
            .Where(h => h.OrderId == orderId).OrderBy(h => h.ChangedAt).Select(h => h.ToStatus).ToListAsync());
        history.Should().Equal(
            OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Preparing);

        var again = await kitchen.PostAsync($"/api/v1/orders/{orderId}/recall", null);
        again.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task AnOrderReadyForLongerThanTwoMinutes_CannotBeRecalled()
    {
        var owner = await SignInAsync("owner@demo.com");
        var orderId = await PlaceOrderAsync(owner);
        foreach (var status in new[] { "Confirmed", "Preparing", "Ready" })
            await owner.PatchAsJsonAsync($"/api/v1/orders/{orderId}/status", new { status, note = (string?)null });
        await AsOwnerAsync(db => db.OrderStatusHistories.IgnoreQueryFilters().Where(h => h.OrderId == orderId)
            .ExecuteUpdateAsync(h => h.SetProperty(x => x.ChangedAt, x => x.ChangedAt.AddMinutes(-3))));

        var response = await owner.PostAsync($"/api/v1/orders/{orderId}/recall", null);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync()).Should().Contain("order.recall_expired");
        (await DisplayAsync(owner, await RestaurantIdAsync())).GetProperty("recallable").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task AManagerSetsTheStations_AndTheKitchenReadsThemButCannotChangeThem()
    {
        var manager = await SignInAsync("manager@demo.com");
        var kitchen = await SignInAsync("kitchen@demo.com");
        var url = $"/api/v1/restaurants/{await RestaurantIdAsync()}/kitchen/settings";

        var before = await DataAsync(await kitchen.GetAsync(url));
        before.GetProperty("warnAfterMinutes").GetInt32().Should().Be(10);
        before.GetProperty("lateAfterMinutes").GetInt32().Should().Be(18);
        var first = before.GetProperty("stations")[0];
        first.GetProperty("name").GetString().Should().Be("Caliente");

        var body = new
        {
            warnAfterMinutes = 7,
            lateAfterMinutes = 12,
            stations = new object[]
            {
                new { id = (Guid?)null, name = "Barra", categoryIds = Array.Empty<Guid>() },
                new { id = (Guid?)Id(first), name = "Plancha", categoryIds = Categories(first) },
            },
        };
        (await kitchen.PutAsJsonAsync(url, body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await manager.PutAsJsonAsync(url, body)).StatusCode.Should().Be(HttpStatusCode.OK);

        var after = await DataAsync(await kitchen.GetAsync(url));
        after.GetProperty("lateAfterMinutes").GetInt32().Should().Be(12);
        var stations = after.GetProperty("stations").EnumerateArray().ToList();
        stations.Select(s => s.GetProperty("name").GetString()).Should().Equal("Barra", "Plancha");
        Id(stations[1]).Should().Be(Id(first));
        Categories(stations[1]).Should().Equal(Categories(first));
    }

    // ── helpers ────────────────────────────────────────────────────────────────

    // Staff login does not run under Row-Level Security yet, so mint the token it would issue.
    private async Task<HttpClient> SignInAsync(string email)
    {
        var user = await AsOwnerAsync(db => db.Users.IgnoreQueryFilters().SingleAsync(u => u.Email.Value == email));
        return ClientWithToken(Factory.Services.GetRequiredService<IJwtTokenService>().GenerateAccessToken(user, user.TenantId).Token);
    }

    private Task<Guid> RestaurantIdAsync() =>
        AsOwnerAsync(db => db.Restaurants.IgnoreQueryFilters().Select(r => r.Id).FirstAsync());

    private async Task<Guid> PlaceOrderAsync(HttpClient staff)
    {
        var (tableId, productId) = await AsOwnerAsync(async db => (
            (await db.Tables.IgnoreQueryFilters().FirstAsync(t => t.QrCode == SeededQrCode)).Id,
            (await db.Products.IgnoreQueryFilters().FirstAsync(p => p.IsAvailable && p.OptionGroups.Count == 0)).Id));

        var response = await staff.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId, items = new[] { new { productId, quantity = 2, notes = "Alergia: mostaza" } }, source = "Manual",
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await DataAsync(response)).GetProperty("orderId").GetGuid();
    }

    private static async Task<JsonElement> DisplayAsync(HttpClient client, Guid restaurantId)
    {
        var response = await client.GetAsync($"/api/v1/restaurants/{restaurantId}/kitchen");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await DataAsync(response);
    }

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");

    private static List<JsonElement> Tickets(JsonElement display) => [.. display.GetProperty("tickets").EnumerateArray()];
    private static Guid Id(JsonElement element) => element.GetProperty("id").GetGuid();
    private static Guid[] Categories(JsonElement station) =>
        [.. station.GetProperty("categoryIds").EnumerateArray().Select(c => c.GetGuid())];
}
