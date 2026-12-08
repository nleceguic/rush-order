using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.API.IntegrationTests.Menu;

/// <summary>
/// A guest reading the menu hears when staff sell a dish out, and the menu they reload still lists
/// it, flagged as unavailable.
/// </summary>
public sealed class MenuAvailabilityLiveTests : RlsIntegrationTestBase
{
    private static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(10);

    public MenuAvailabilityLiveTests(RlsApiFactory factory) : base(factory) { }

    [Fact]
    public async Task StaffSellsOutADish_GuestHearsIt_AndTheMenuKeepsItFlagged()
    {
        var anonymous = Factory.CreateClient();
        var qrResponse = await anonymous.GetAsync($"/api/v1/qr/{SeededQrCode}");
        qrResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var table = (await qrResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var restaurantId = table.GetProperty("restaurantId").GetGuid();
        var sessionToken = table.GetProperty("sessionToken").GetString()!;

        var productId = await AsOwnerAsync(db => db.Products.IgnoreQueryFilters()
            .Where(p => p.RestaurantId == restaurantId && p.IsAvailable && p.OptionGroups.Count == 0)
            .Select(p => p.Id)
            .FirstAsync());

        await using var guestHub = Connect(sessionToken);
        var received = new TaskCompletionSource<(string ProductId, bool IsAvailable)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        guestHub.On<string, bool>("ProductAvailabilityChanged", (id, isAvailable) =>
        {
            if (id == productId.ToString()) received.TrySetResult((id, isAvailable));
        });
        await guestHub.StartAsync();
        await guestHub.InvokeAsync("JoinMenuAsync");

        var staff = ClientWithToken(await StaffTokenAsync("waiter@demo.com"));
        var toggle = await staff.PatchAsync($"/api/v1/menu/products/{productId}/availability", null);
        toggle.StatusCode.Should().Be(HttpStatusCode.OK, await toggle.Content.ReadAsStringAsync());

        var (_, isAvailable) = await received.Task.WaitAsync(EventTimeout);
        isAvailable.Should().BeFalse();

        var menu = await (await anonymous.GetAsync($"/api/v1/menu/public/{SeededQrCode}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var listed = menu.GetProperty("data").GetProperty("categories").EnumerateArray()
            .SelectMany(c => c.GetProperty("products").EnumerateArray())
            .Single(p => p.GetProperty("id").GetGuid() == productId);
        listed.GetProperty("isAvailable").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task FollowingTheMenu_RequiresATableSessionToken()
    {
        var handler = Factory.Server.CreateHandler();
        await using var connection = new HubConnectionBuilder()
            .WithUrl("http://localhost/ws/order-tracking", options => options.HttpMessageHandlerFactory = _ => handler)
            .Build();
        await connection.StartAsync();

        var join = () => connection.InvokeAsync("JoinMenuAsync");

        await join.Should().ThrowAsync<HubException>();
    }

    private async Task<string> StaffTokenAsync(string email)
    {
        // Staff login does not run under Row-Level Security yet, so mint the token the login
        // endpoint would issue.
        var user = await AsOwnerAsync(db => db.Users.IgnoreQueryFilters().SingleAsync(u => u.Email.Value == email));
        var jwt = Factory.Services.GetRequiredService<IJwtTokenService>();
        return jwt.GenerateAccessToken(user, user.TenantId).Token;
    }

    private HubConnection Connect(string token)
    {
        var handler = Factory.Server.CreateHandler();
        return new HubConnectionBuilder()
            .WithUrl("http://localhost/ws/order-tracking", options =>
            {
                options.HttpMessageHandlerFactory = _ => handler;
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();
    }
}
