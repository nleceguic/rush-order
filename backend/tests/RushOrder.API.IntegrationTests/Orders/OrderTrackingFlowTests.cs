using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.API.IntegrationTests.Orders;

/// <summary>
/// A guest follows their order from the table with Row-Level Security enforced: the screen reads
/// the full state, every status change reaches the table on OrderTrackingHub, and a browser that
/// asked for it gets one web push when the order is ready.
/// </summary>
public sealed class OrderTrackingFlowTests : RlsIntegrationTestBase
{
    private static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(10);
    private const string PushEndpoint = "https://fcm.googleapis.com/fcm/send/tracking-test";

    public OrderTrackingFlowTests(RlsApiFactory factory) : base(factory) { }

    [Fact]
    public async Task GuestFollowsTheOrder_LiveOverSignalR_AndIsPushedOnceWhenReady()
    {
        var pushes = Factory.Services.GetRequiredService<CapturingWebPushSender>();
        pushes.Clear();

        var (tableId, sessionToken) = await OpenTableAsync();
        var guest = ClientWithToken(sessionToken);
        var orderId = await PlaceOrderAsync(guest, tableId);

        // ── The screen opens with the full state ─────────────────────────────
        var tracking = await TrackingAsync(guest, orderId);
        tracking.GetProperty("status").GetString().Should().Be("Pending");
        tracking.GetProperty("tableName").GetString().Should().Be("Mesa 1");
        tracking.GetProperty("estimatedReadyAt").ValueKind.Should().Be(JsonValueKind.String);
        Statuses(tracking).Should().Equal("Pending");

        // ── The guest listens at the table and asks for the ready push ───────
        await using var hub = Connect(sessionToken);
        var events = Channel.CreateUnbounded<JsonElement>();
        hub.On<JsonElement>("OrderStatusChanged", payload => events.Writer.TryWrite(payload.Clone()));
        await hub.StartAsync();
        await hub.InvokeAsync("JoinTableAsync");

        var subscribe = await guest.PutAsJsonAsync($"/api/v1/orders/{orderId}/push-subscription", new
        {
            endpoint = PushEndpoint,
            keys = new { p256dh = "BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM", auth = "tBHItJI5svbpez7KI4CCXg" },
            language = "es",
        });
        await ShouldBeAsync(subscribe, HttpStatusCode.NoContent, "asking for the ready push");

        // ── Staff move the order along; each change reaches the table ────────
        var staff = ClientWithToken(await StaffTokenAsync("waiter@demo.com"));
        foreach (var status in new[] { "Confirmed", "Preparing", "Ready" })
        {
            var response = await staff.PatchAsJsonAsync($"/api/v1/orders/{orderId}/status", new { status, note = (string?)null });
            await ShouldBeAsync(response, HttpStatusCode.NoContent, $"moving the order to {status}");

            var update = await NextAsync(events, orderId);
            update.GetProperty("status").GetString().Should().Be(status);
            update.GetProperty("changedAt").ValueKind.Should().Be(JsonValueKind.String);
        }

        // ── One push, in the guest's language, that opens the tracking screen ─
        pushes.Sent.Should().ContainSingle();
        var (target, message) = pushes.Sent.Single();
        target.Endpoint.Should().Be(PushEndpoint);
        message.Title.Should().Be("Tu pedido está listo");
        message.Body.Should().Contain("Mesa 1");
        message.Url.Should().Be($"/menu/{SeededQrCode}/orders/{orderId}");

        // ── Taken back by the kitchen and ready again: told again ─────────────
        var kitchen = ClientWithToken(await StaffTokenAsync("kitchen@demo.com"));
        await ShouldBeAsync(await kitchen.PostAsync($"/api/v1/orders/{orderId}/recall", null), HttpStatusCode.NoContent, "recalling the order");
        (await NextAsync(events, orderId)).GetProperty("status").GetString().Should().Be("Preparing");
        await ShouldBeAsync(
            await kitchen.PatchAsJsonAsync($"/api/v1/orders/{orderId}/status", new { status = "Ready", note = (string?)null }),
            HttpStatusCode.NoContent, "marking it ready again");
        (await NextAsync(events, orderId)).GetProperty("status").GetString().Should().Be("Ready");
        pushes.Sent.Should().HaveCount(2);

        // ── Reading again after a reconnection gives every step ──────────────
        var after = await TrackingAsync(guest, orderId);
        after.GetProperty("status").GetString().Should().Be("Ready");
        Statuses(after).Should().Equal("Pending", "Confirmed", "Preparing", "Ready");

        // ── Served: the subscription is spent ────────────────────────────────
        await ShouldBeAsync(
            await staff.PatchAsJsonAsync($"/api/v1/orders/{orderId}/status", new { status = "Served", note = (string?)null }),
            HttpStatusCode.NoContent, "serving the order");
        var left = await AsOwnerAsync(db => db.OrderPushSubscriptions.IgnoreQueryFilters().CountAsync(s => s.OrderId == orderId));
        left.Should().Be(0, "a subscription is spent once its order is served");

        // ── A ready order takes no new subscriptions ──────────────────────────
        var late = await guest.PutAsJsonAsync($"/api/v1/orders/{orderId}/push-subscription", new
        {
            endpoint = PushEndpoint,
            keys = new { p256dh = "key", auth = "auth" },
            language = "es",
        });
        late.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task GuestSeesTheTablesOpenRequests_ButNotAnotherTablesOrder()
    {
        var (tableId, sessionToken) = await OpenTableAsync();
        var guest = ClientWithToken(sessionToken);

        var call = await guest.PostAsJsonAsync("/api/v1/service-requests", new { tableId, type = "CallWaiter" });
        await ShouldBeAsync(call, HttpStatusCode.Created, "calling the waiter");

        var open = await guest.GetAsync($"/api/v1/tables/{tableId}/service-requests");
        await ShouldBeAsync(open, HttpStatusCode.OK, "reading the table's open requests");
        var requests = (await open.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").EnumerateArray().ToList();
        requests.Should().ContainSingle();
        requests[0].GetProperty("type").GetString().Should().Be("CallWaiter");
        requests[0].GetProperty("status").GetString().Should().Be("Pending");

        var otherOrderId = await AsOwnerAsync(db => db.Orders.IgnoreQueryFilters()
            .Where(o => o.TableId != tableId)
            .Select(o => (Guid?)o.Id)
            .FirstOrDefaultAsync());
        otherOrderId.Should().NotBeNull("the demo seed has orders on other tables");

        (await guest.GetAsync($"/api/v1/orders/{otherOrderId}/tracking")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await guest.PutAsJsonAsync($"/api/v1/orders/{otherOrderId}/push-subscription", new
        {
            endpoint = PushEndpoint,
            keys = new { p256dh = "key", auth = "auth" },
        })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── helpers ────────────────────────────────────────────────────────────────

    private async Task<(Guid TableId, string SessionToken)> OpenTableAsync()
    {
        var response = await Factory.CreateClient().GetAsync($"/api/v1/qr/{SeededQrCode}");
        await ShouldBeAsync(response, HttpStatusCode.OK, "resolving the table QR");
        var table = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        return (table.GetProperty("tableId").GetGuid(), table.GetProperty("sessionToken").GetString()!);
    }

    private static async Task<JsonElement> TrackingAsync(HttpClient guest, Guid orderId)
    {
        var response = await guest.GetAsync($"/api/v1/orders/{orderId}/tracking");
        await ShouldBeAsync(response, HttpStatusCode.OK, "reading the order's tracking");
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
    }

    private static List<string?> Statuses(JsonElement tracking)
        => tracking.GetProperty("history").EnumerateArray().Select(h => h.GetProperty("status").GetString()).ToList();

    private async Task<string> StaffTokenAsync(string email)
    {
        // Staff login does not run under Row-Level Security yet, so mint the token the login
        // endpoint would issue.
        var user = await AsOwnerAsync(db => db.Users.IgnoreQueryFilters().SingleAsync(u => u.Email.Value == email));
        var jwt = Factory.Services.GetRequiredService<IJwtTokenService>();
        return jwt.GenerateAccessToken(user, user.TenantId).Token;
    }

    private async Task<Guid> PlaceOrderAsync(HttpClient guest, Guid tableId)
    {
        var productId = await AsOwnerAsync(db => db.Products.IgnoreQueryFilters()
            .Where(p => p.IsAvailable && p.OptionGroups.Count == 0 && db.Tables.IgnoreQueryFilters()
                .Any(t => t.Id == tableId && t.RestaurantId == p.RestaurantId))
            .Select(p => p.Id)
            .FirstAsync());

        var response = await guest.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            customerId = (Guid?)null,
            items = new[] { new { productId, quantity = 1, notes = (string?)null } },
            notes = (string?)null,
            source = "QR"
        });
        await ShouldBeAsync(response, HttpStatusCode.Created, "placing the order");
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("orderId").GetGuid();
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

    private static async Task<JsonElement> NextAsync(Channel<JsonElement> events, Guid orderId)
    {
        using var timeout = new CancellationTokenSource(EventTimeout);
        try
        {
            while (true)
            {
                var payload = await events.Reader.ReadAsync(timeout.Token);
                if (payload.GetProperty("orderId").GetGuid() == orderId) return payload;
            }
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"No OrderStatusChanged for order {orderId} within {EventTimeout.TotalSeconds} s.");
        }
    }

    private static async Task ShouldBeAsync(HttpResponseMessage response, HttpStatusCode expected, string step)
    {
        if (response.StatusCode == expected) return;

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(expected, $"{step} should succeed, but the API answered: {body}");
    }
}
