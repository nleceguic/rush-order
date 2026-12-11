using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.SignalR;

public sealed class SignalRTests : IntegrationTestBase
{
    public SignalRTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task CreateOrder_TriggersSignalR_OrderReceived_Event()
    {
        var (ownerClient, accessToken, _) = await Auth.LoginAsync(
            TestConstants.OwnerEmail, TestConstants.DemoPassword);

        Guid restaurantId;
        Guid tableId;
        Guid productId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var restaurant = await db.Restaurants.IgnoreQueryFilters().FirstAsync();
            restaurantId = restaurant.Id;

            var table = await db.Tables.IgnoreQueryFilters()
                .Where(t => t.RestaurantId == restaurant.Id && t.Status == TableStatus.Free)
                .FirstAsync();
            tableId = table.Id;

            var product = await db.Products.IgnoreQueryFilters()
                .Where(p => p.RestaurantId == restaurant.Id && p.IsAvailable && p.OptionGroups.Count == 0)
                .FirstAsync();
            productId = product.Id;
        }

        // ── Connect SignalR client using the in-process server handler ────────
        var handler = Factory.Server.CreateHandler();
        await using var connection = new HubConnectionBuilder()
            .WithUrl("http://localhost/ws/restaurant", options =>
            {
                options.HttpMessageHandlerFactory = _ => handler;
                options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
            })
            .Build();

        var eventReceived = new TaskCompletionSource<JsonElement>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        connection.On<JsonElement>("OrderReceived", payload =>
            eventReceived.TrySetResult(payload));

        await connection.StartAsync();
        await connection.InvokeAsync("JoinRestaurantAsync", restaurantId.ToString());

        // ── Place order via HTTP ──────────────────────────────────────────────
        var createResp = await ownerClient.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            customerId = (Guid?)null,
            items = new[] { new { productId, quantity = 1, notes = (string?)null } },
            notes  = (string?)null,
            source = "QR"
        });
        createResp.EnsureSuccessStatusCode();

        // ── Wait for the hub event (max 5 seconds) ───────────────────────────
        var completedFirst = await Task.WhenAny(
            eventReceived.Task,
            Task.Delay(TimeSpan.FromSeconds(5)));

        completedFirst.Should().BeSameAs(eventReceived.Task,
            "OrderPlacedEventHandler should broadcast 'OrderReceived' to restaurant:{id} group within 5 seconds");

        var eventPayload = await eventReceived.Task;
        eventPayload.ValueKind.Should().NotBe(JsonValueKind.Undefined,
            "the event payload must not be empty");
    }

    [Fact]
    public async Task OpeningATable_SendsTableStatusChanged_AfterTheChangeIsSaved()
    {
        var (owner, accessToken, _) = await Auth.LoginAsync(TestConstants.OwnerEmail, TestConstants.DemoPassword);
        var (restaurantId, tableId, _) = await SeededIdsAsync();
        await using var connection = await ConnectAsync(accessToken, restaurantId);

        // Read back from inside the handler: an event sent before the commit would find the old status.
        var seen = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<string, string>("TableStatusChanged", async (id, _) =>
        {
            if (id != tableId.ToString()) return;
            var plan = await owner.GetFromJsonAsync<JsonElement>($"/api/v1/tables/floorplan?restaurantId={restaurantId}");
            seen.TrySetResult(plan.GetProperty("data").EnumerateArray()
                .Single(t => t.GetProperty("id").GetGuid() == tableId).GetProperty("status").GetString());
        });

        (await owner.PostAsJsonAsync($"/api/v1/tables/{tableId}/open", new { guestCount = 2 })).EnsureSuccessStatusCode();

        (await seen.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be("Occupied");
    }

    [Fact]
    public async Task AddingADishToAPlacedOrder_SendsOrderItemsChanged_AfterTheChangeIsSaved()
    {
        var (owner, accessToken, _) = await Auth.LoginAsync(TestConstants.OwnerEmail, TestConstants.DemoPassword);
        var (restaurantId, tableId, productId) = await SeededIdsAsync();
        var created = await owner.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId, items = new[] { new { productId, quantity = 1 } }, source = "Manual",
        });
        created.EnsureSuccessStatusCode();
        var orderId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("orderId").GetGuid();
        await using var connection = await ConnectAsync(accessToken, restaurantId);

        var seen = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<string>("OrderItemsChanged", async id =>
        {
            if (id != orderId.ToString()) return;
            var order = await owner.GetFromJsonAsync<JsonElement>($"/api/v1/orders/{orderId}");
            seen.TrySetResult(order.GetProperty("data").GetProperty("items")[0].GetProperty("quantity").GetInt32());
        });

        (await owner.PostAsJsonAsync($"/api/v1/orders/{orderId}/items", new { productId, quantity = 2 })).EnsureSuccessStatusCode();

        (await seen.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be(3);
    }

    private async Task<(Guid RestaurantId, Guid TableId, Guid ProductId)> SeededIdsAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var restaurant = await db.Restaurants.IgnoreQueryFilters().FirstAsync();
        var table = await db.Tables.IgnoreQueryFilters()
            .FirstAsync(t => t.RestaurantId == restaurant.Id && t.Status == TableStatus.Free);
        var product = await db.Products.IgnoreQueryFilters()
            .FirstAsync(p => p.RestaurantId == restaurant.Id && p.IsAvailable && p.OptionGroups.Count == 0);
        return (restaurant.Id, table.Id, product.Id);
    }

    private async Task<HubConnection> ConnectAsync(string accessToken, Guid restaurantId)
    {
        var handler = Factory.Server.CreateHandler();
        var connection = new HubConnectionBuilder()
            .WithUrl("http://localhost/ws/restaurant", options =>
            {
                options.HttpMessageHandlerFactory = _ => handler;
                options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
            })
            .Build();
        await connection.StartAsync();
        await connection.InvokeAsync("JoinRestaurantAsync", restaurantId.ToString());
        return connection;
    }
}
