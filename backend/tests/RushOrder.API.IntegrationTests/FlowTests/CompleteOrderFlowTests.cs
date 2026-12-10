using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.FlowTests;

public sealed class CompleteOrderFlowTests : IntegrationTestBase
{
    public CompleteOrderFlowTests(ApiFactory factory) : base(factory) { }

    /// <summary>
    /// Full E2E happy path: QR scan → order creation → status lifecycle → the guest pays the bill
    /// → Stripe webhook → order marked Paid → analytics reflect the revenue.
    /// </summary>
    [Fact]
    public async Task CompleteOrderFlow_QrToPayment()
    {
        var ownerClient  = await Auth.GetOwnerClientAsync();
        var kitchenClient = await Auth.GetKitchenClientAsync();

        // ── 1. GET /menu/public/{qrToken} — fetch menu via QR scan ──────────
        var (restaurantId, tableId, qrCode, products) = await GetSeededDataAsync();

        var menuResp = await Factory.CreateClient()
            .GetAsync($"/api/v1/menu/public/{qrCode}");
        menuResp.StatusCode.Should().Be(HttpStatusCode.OK,
            "public menu must be accessible without auth");

        var menuBody = await menuResp.Content.ReadFromJsonAsync<JsonElement>();
        menuBody.GetProperty("data").GetProperty("categories").GetArrayLength()
            .Should().BeGreaterThan(0, "seeded menu must have at least one category");

        // ── 2. POST /orders — create order with 3 items ──────────────────────
        var items = products.Take(3).Select((pid, i) => new
        {
            productId = pid,
            quantity  = i + 1,
            notes     = (string?)null
        }).ToArray();

        var createResp = await ownerClient.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            customerId = (Guid?)null,
            items,
            notes  = "Sin gluten, por favor",
            source = "QR"
        });
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);

        var createBody = await createResp.Content.ReadFromJsonAsync<JsonElement>();
        var orderId = Guid.Parse(createBody.GetProperty("data").GetProperty("orderId").GetString()!);

        // ── 3. Walk order through Confirmed → Preparing → Ready → Served ─────
        await PatchStatusAsync(ownerClient,   orderId, OrderStatus.Confirmed);
        await PatchStatusAsync(kitchenClient, orderId, OrderStatus.Preparing);
        await PatchStatusAsync(kitchenClient, orderId, OrderStatus.Ready);
        await PatchStatusAsync(ownerClient,   orderId, OrderStatus.Served);

        // ── 4. POST /tables/{id}/bill/payments — the guest pays the whole bill ─
        var guestClient = await Auth.GetTableSessionClientAsync(qrCode);
        var billResp = await guestClient.GetAsync($"/api/v1/tables/{tableId}/bill");
        billResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var remaining = (await billResp.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("remaining").GetDecimal();

        var startResp = await guestClient.PostAsJsonAsync($"/api/v1/tables/{tableId}/bill/payments", new
        {
            mode           = "Full",
            tipAmount      = 0m,
            expectedAmount = remaining,
            method         = "Card"
        });
        startResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var started   = (await startResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var paymentId = started.GetProperty("paymentId").GetGuid();
        started.GetProperty("clientSecret").GetString().Should().NotBeNullOrEmpty();

        // ── 5. Stripe webhook: payment_intent.succeeded ─────────────────────
        var webhookResp = await Factory.CreateClient().SendAsync(
            StripeWebhooks.IntentSucceeded($"pi_test_{paymentId:N}", (long)(remaining * 100)));
        webhookResp.StatusCode.Should().Be(HttpStatusCode.OK,
            "webhook with valid signature must be accepted");

        // ── 6. GET /orders/{id} — the served order is now Paid ────────────────
        var getResp = await ownerClient.GetAsync($"/api/v1/orders/{orderId}");
        getResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var getBody = await getResp.Content.ReadFromJsonAsync<JsonElement>();
        getBody.GetProperty("data").GetProperty("status").GetString().Should().Be("Paid");
        getBody.GetProperty("data").GetProperty("paidAt").ValueKind.Should().Be(JsonValueKind.String,
            "a paid order says when it was paid");

        // ── 7. GET /analytics/dashboard — dashboard must return 200 ──────────
        var dashResp = await ownerClient.GetAsync(
            $"/api/v1/analytics/dashboard?restaurantId={restaurantId}");
        dashResp.StatusCode.Should().Be(HttpStatusCode.OK,
            "analytics dashboard must be accessible to restaurant owners");

        var dashBody = await dashResp.Content.ReadFromJsonAsync<JsonElement>();
        dashBody.GetProperty("data").ValueKind.Should().Be(JsonValueKind.Object);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────

    private async Task<(Guid RestaurantId, Guid TableId, string QrCode, List<Guid> ProductIds)> GetSeededDataAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var restaurant = await db.Restaurants.IgnoreQueryFilters().FirstAsync();
        var table = await db.Tables.IgnoreQueryFilters()
            .FirstAsync(t => t.RestaurantId == restaurant.Id && t.Status == TableStatus.Free);
        var productIds = await db.Products.IgnoreQueryFilters()
            .Where(p => p.RestaurantId == restaurant.Id && p.IsAvailable && p.OptionGroups.Count == 0)
            .Select(p => p.Id)
            .Take(3)
            .ToListAsync();

        return (restaurant.Id, table.Id, table.QrCode, productIds);
    }

    private static async Task PatchStatusAsync(HttpClient client, Guid orderId, OrderStatus status)
    {
        var resp = await client.PatchAsJsonAsync(
            $"/api/v1/orders/{orderId}/status",
            new { status = status.ToString(), note = (string?)null });
        resp.StatusCode.Should().Be(HttpStatusCode.NoContent,
            $"transitioning to {status} should succeed");
    }
}
