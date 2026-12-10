using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.SignalR;

/// <summary>Staff hear when a manager sets a dish's stock low, and the home screen's low stock
/// list read after the alert already has the new figure.</summary>
public sealed class LowStockAlertTests : IntegrationTestBase
{
    public LowStockAlertTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task SettingStockLow_SendsLowStockAlert_AfterItIsSaved()
    {
        var (owner, accessToken, _) = await Auth.LoginAsync(TestConstants.OwnerEmail, TestConstants.DemoPassword);

        Guid restaurantId, productId;
        string productName;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.IgnoreQueryFilters().OrderBy(p => p.Name).FirstAsync();
            product.EnableStockTracking(20);
            await db.SaveChangesAsync();
            (restaurantId, productId, productName) = (product.RestaurantId, product.Id, product.Name);
        }

        var handler = Factory.Server.CreateHandler();
        await using var connection = new HubConnectionBuilder()
            .WithUrl("http://localhost/ws/restaurant", options =>
            {
                options.HttpMessageHandlerFactory = _ => handler;
                options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
            })
            .Build();
        var alert = new TaskCompletionSource<(string Id, string Name, int Remaining, int Listed)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<string, string, int>("LowStockAlert", async (id, name, remaining) =>
        {
            // Read the home screen's list the moment the alert arrives, as the staff app does.
            var listed = await owner.GetFromJsonAsync<LowStockEnvelope>(
                $"/api/v1/analytics/home/low-stock?restaurantId={restaurantId}");
            alert.TrySetResult((id, name, remaining,
                listed!.Data.SingleOrDefault(p => p.ProductId == productId)?.Remaining ?? -1));
        });
        await connection.StartAsync();
        await connection.InvokeAsync("JoinRestaurantAsync", restaurantId.ToString());

        var response = await owner.PutAsJsonAsync($"/api/v1/menu/products/{productId}/stock", new { quantity = 4 });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());

        var received = await alert.Task.WaitAsync(TimeSpan.FromSeconds(10));
        received.Should().Be((productId.ToString(), productName, 4, 4));
    }

    [Fact]
    public async Task SettingStockAboveTheThreshold_SendsNoAlert()
    {
        var (owner, accessToken, _) = await Auth.LoginAsync(TestConstants.OwnerEmail, TestConstants.DemoPassword);

        Guid restaurantId, productId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.IgnoreQueryFilters().OrderBy(p => p.Name).FirstAsync();
            product.EnableStockTracking(20);
            await db.SaveChangesAsync();
            (restaurantId, productId) = (product.RestaurantId, product.Id);
        }

        var handler = Factory.Server.CreateHandler();
        await using var connection = new HubConnectionBuilder()
            .WithUrl("http://localhost/ws/restaurant", options =>
            {
                options.HttpMessageHandlerFactory = _ => handler;
                options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
            })
            .Build();
        var alerts = 0;
        connection.On<string, string, int>("LowStockAlert", (_, _, _) => Interlocked.Increment(ref alerts));
        await connection.StartAsync();
        await connection.InvokeAsync("JoinRestaurantAsync", restaurantId.ToString());

        var response = await owner.PutAsJsonAsync($"/api/v1/menu/products/{productId}/stock", new { quantity = 12 });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        // An alert would come straight after the save; give it time to arrive.
        await Task.Delay(TimeSpan.FromSeconds(1));
        alerts.Should().Be(0);
    }

    private sealed record LowStockEnvelope(List<LowStockItem> Data);

    private sealed record LowStockItem(Guid ProductId, string Name, int Remaining, bool IsAvailable);
}
