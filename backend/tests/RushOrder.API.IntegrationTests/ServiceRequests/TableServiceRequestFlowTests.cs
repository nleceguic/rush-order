using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Enums;

namespace RushOrder.API.IntegrationTests.ServiceRequests;

/// <summary>
/// Calling the waiter and asking for the bill end to end, with Row-Level Security enforced: the
/// guest only holds the table session token from the QR code, staff hear about it on
/// RestaurantHub, the guest hears back on OrderTrackingHub, and paying the table closes the
/// bill request.
/// </summary>
public sealed class TableServiceRequestFlowTests : RlsIntegrationTestBase
{
    private static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(10);

    public TableServiceRequestFlowTests(RlsApiFactory factory) : base(factory) { }

    [Fact]
    public async Task GuestAsksForTheBill_StaffAcknowledges_GuestSeesIt_AndPayingTheTableResolvesIt()
    {
        // ── Guest scans the QR code and places an order ───────────────────────
        var anonymous = Factory.CreateClient();
        var qrResponse = await anonymous.GetAsync($"/api/v1/qr/{SeededQrCode}");
        await ShouldBeAsync(qrResponse, HttpStatusCode.OK, "resolving the table QR");
        var table = (await qrResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var tableId = table.GetProperty("tableId").GetGuid();
        var restaurantId = table.GetProperty("restaurantId").GetGuid();
        var sessionToken = table.GetProperty("sessionToken").GetString()!;
        var guest = ClientWithToken(sessionToken);

        await PlaceOrderAsync(guest, tableId);

        // ── Staff and guest listen ────────────────────────────────────────────
        var staffToken = await StaffTokenAsync("waiter@demo.com");
        var staff = ClientWithToken(staffToken);

        await using var staffHub = Connect("/ws/restaurant", staffToken);
        var staffEvents = Listen(staffHub, "ServiceRequestCreated", "ServiceRequestUpdated");
        await staffHub.StartAsync();
        await staffHub.InvokeAsync("JoinRestaurantAsync", restaurantId.ToString());

        await using var guestHub = Connect("/ws/order-tracking", sessionToken);
        var guestEvents = Listen(guestHub, "ServiceRequestUpdated");
        await guestHub.StartAsync();
        await guestHub.InvokeAsync("JoinTableAsync");

        // ── Guest asks for the bill; asking again returns the same request ────
        var createResponse = await guest.PostAsJsonAsync("/api/v1/service-requests", new { tableId, type = "RequestBill" });
        await ShouldBeAsync(createResponse, HttpStatusCode.Created, "asking for the bill");
        var requestId = (await createResponse.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("id").GetGuid();

        var repeatResponse = await guest.PostAsJsonAsync("/api/v1/service-requests", new { tableId, type = "RequestBill" });
        await ShouldBeAsync(repeatResponse, HttpStatusCode.OK, "asking for the bill again");
        (await repeatResponse.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("id").GetGuid().Should().Be(requestId);

        // ── Staff receive it in real time and in the open list ────────────────
        var created = await staffEvents.NextAsync("ServiceRequestCreated", requestId);
        created.GetProperty("tableId").GetGuid().Should().Be(tableId);
        created.GetProperty("tableName").GetString().Should().Be("Mesa 1");
        created.GetProperty("type").GetString().Should().Be("RequestBill");
        created.GetProperty("status").GetString().Should().Be("Pending");

        (await OpenRequestStatusAsync(staff, restaurantId, requestId)).Should().Be("Pending");

        // ── Staff acknowledge it; the guest sees the change ───────────────────
        var ackResponse = await staff.PostAsync($"/api/v1/service-requests/{requestId}/acknowledge", null);
        await ShouldBeAsync(ackResponse, HttpStatusCode.OK, "acknowledging the request");

        (await guestEvents.NextAsync("ServiceRequestUpdated", requestId))
            .GetProperty("status").GetString().Should().Be("Acknowledged");

        // ── Paying part of the bill leaves it open ────────────────────────────
        await PlaceOrderAsync(guest, tableId);

        await PayHalfAsync(staff, tableId);
        (await OpenRequestStatusAsync(staff, restaurantId, requestId)).Should().Be("Acknowledged");

        // ── Paying the rest resolves it, and everyone hears about it ──────
        await PayHalfAsync(staff, tableId);

        (await guestEvents.NextAsync("ServiceRequestUpdated", requestId))
            .GetProperty("status").GetString().Should().Be("Resolved");
        (await staffEvents.NextAsync("ServiceRequestUpdated", requestId, status: "Resolved"))
            .GetProperty("resolvedAt").ValueKind.Should().Be(JsonValueKind.String);
        (await OpenRequestStatusAsync(staff, restaurantId, requestId)).Should().BeNull();

        var resolvedBy = await AsOwnerAsync(db => db.TableServiceRequests.IgnoreQueryFilters()
            .Where(r => r.Id == requestId)
            .Select(r => new { r.Status, r.ResolvedByUserId, r.AcknowledgedByUserId })
            .SingleAsync());
        resolvedBy.Status.Should().Be(TableServiceRequestStatus.Resolved);
        resolvedBy.ResolvedByUserId.Should().BeNull("the payment resolved it, not a person");
        resolvedBy.AcknowledgedByUserId.Should().NotBeNull();
    }

    [Fact]
    public async Task GuestCannotAskForAnotherTable_NorHandleRequests()
    {
        var anonymous = Factory.CreateClient();
        var table = (await (await anonymous.GetAsync($"/api/v1/qr/{SeededQrCode}"))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var tableId = table.GetProperty("tableId").GetGuid();
        var guest = ClientWithToken(table.GetProperty("sessionToken").GetString()!);

        var otherTableId = await AsOwnerAsync(db => db.Tables.IgnoreQueryFilters()
            .Where(t => t.Id != tableId && t.RestaurantId == table.GetProperty("restaurantId").GetGuid())
            .Select(t => t.Id)
            .FirstAsync());

        var otherTable = await guest.PostAsJsonAsync("/api/v1/service-requests", new { tableId = otherTableId, type = "CallWaiter" });
        otherTable.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var own = await guest.PostAsJsonAsync("/api/v1/service-requests", new { tableId, type = "CallWaiter" });
        await ShouldBeAsync(own, HttpStatusCode.Created, "calling the waiter");
        var requestId = (await own.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetGuid();

        (await guest.PostAsync($"/api/v1/service-requests/{requestId}/acknowledge", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await guest.PostAsync($"/api/v1/service-requests/{requestId}/resolve", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await guest.GetAsync($"/api/v1/service-requests?restaurantId={table.GetProperty("restaurantId").GetGuid()}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ── helpers ────────────────────────────────────────────────────────────────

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
        // Any available product of the table's restaurant will do; the database is the quickest
        // place to find one.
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

    /// <summary>Takes one of two equal shares at the till; the second one settles the bill.</summary>
    private static async Task PayHalfAsync(HttpClient staff, Guid tableId)
    {
        var billResponse = await staff.GetAsync($"/api/v1/tables/{tableId}/bill");
        await ShouldBeAsync(billResponse, HttpStatusCode.OK, "reading the bill");
        var bill = (await billResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var share = bill.GetProperty("equalSharesTaken").GetInt32() == 0
            ? Math.Ceiling(bill.GetProperty("total").GetDecimal() * 100 / 2) / 100
            : bill.GetProperty("remaining").GetDecimal();

        var response = await staff.PostAsJsonAsync($"/api/v1/tables/{tableId}/bill/till-payments", new
        {
            requestId = Guid.NewGuid(), mode = "Equal", splitParts = 2, tipAmount = 0m, expectedAmount = share, method = "Cash",
        });
        await ShouldBeAsync(response, HttpStatusCode.OK, "paying half of the bill");
    }

    private static async Task<string?> OpenRequestStatusAsync(HttpClient staff, Guid restaurantId, Guid requestId)
    {
        var response = await staff.GetAsync($"/api/v1/service-requests?restaurantId={restaurantId}");
        await ShouldBeAsync(response, HttpStatusCode.OK, "listing open requests");
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").EnumerateArray()
            .Where(r => r.GetProperty("id").GetGuid() == requestId)
            .Select(r => r.GetProperty("status").GetString())
            .SingleOrDefault();
    }

    private HubConnection Connect(string path, string token)
    {
        var handler = Factory.Server.CreateHandler();
        return new HubConnectionBuilder()
            .WithUrl($"http://localhost{path}", options =>
            {
                options.HttpMessageHandlerFactory = _ => handler;
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();
    }

    private static HubEvents Listen(HubConnection connection, params string[] methods)
    {
        var events = new HubEvents();
        foreach (var method in methods)
            connection.On<JsonElement>(method, payload => events.Add(method, payload));
        return events;
    }

    private static async Task ShouldBeAsync(HttpResponseMessage response, HttpStatusCode expected, string step)
    {
        if (response.StatusCode == expected) return;

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(expected, $"{step} should succeed, but the API answered: {body}");
    }

    /// <summary>Hub messages in arrival order, consumed by waiting for the next one that matches.</summary>
    private sealed class HubEvents
    {
        private readonly Channel<(string Method, JsonElement Payload)> _channel =
            Channel.CreateUnbounded<(string, JsonElement)>();

        public void Add(string method, JsonElement payload) => _channel.Writer.TryWrite((method, payload.Clone()));

        public async Task<JsonElement> NextAsync(string method, Guid requestId, string? status = null)
        {
            using var timeout = new CancellationTokenSource(EventTimeout);
            try
            {
                while (true)
                {
                    var (received, payload) = await _channel.Reader.ReadAsync(timeout.Token);
                    if (received == method
                        && payload.GetProperty("id").GetGuid() == requestId
                        && (status is null || payload.GetProperty("status").GetString() == status))
                        return payload;
                }
            }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"No {method} for request {requestId} within {EventTimeout.TotalSeconds} s.");
            }
        }
    }
}
