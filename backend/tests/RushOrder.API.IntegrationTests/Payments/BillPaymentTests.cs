using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.Payments;

/// <summary>
/// Guests paying one table's bill from their own phones: the whole bill, equal shares or by dish,
/// with Stripe's webhook as the only thing that marks a payment as done.
/// </summary>
public sealed class BillPaymentTests : IntegrationTestBase
{
    public BillPaymentTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task FullBill_PaidThroughTheWebhook_PaysEveryRoundAndClosesTheTable()
    {
        var table = await FreshTableAsync();
        var first = await PlaceOrderAsync(table.Id, quantity: 2);
        var second = await PlaceOrderAsync(table.Id, quantity: 1);
        await ServeAsync(first, second);
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);
        (await guest.PostAsJsonAsync("/api/v1/service-requests", new { tableId = table.Id, type = "RequestBill" }))
            .EnsureSuccessStatusCode();

        var bill = await GetBillAsync(guest, table.Id);
        bill.GetProperty("rounds").GetInt32().Should().Be(2);
        var total = bill.GetProperty("total").GetDecimal();

        var started = await StartAsync(guest, table.Id, new { mode = "Full", tipAmount = 2.50m, expectedAmount = total, method = "Card" });
        var paymentId = started.GetProperty("paymentId").GetGuid();
        started.GetProperty("chargedAmount").GetDecimal().Should().Be(total + 2.50m);
        Stripe.Intents[IntentOf(paymentId)].Should().Be(Cents(total + 2.50m), "the tip is charged with the bill");

        (await PaymentStatusAsync(guest, paymentId)).Should().Be("Pending", "only the webhook completes a payment");

        await SucceedAsync(paymentId, total + 2.50m);

        (await PaymentStatusAsync(guest, paymentId)).Should().Be("Completed");
        var paidFor = (await guest.GetFromJsonAsync<JsonElement>($"/api/v1/payments/bill/{paymentId}"))
            .GetProperty("data").GetProperty("orderIds").EnumerateArray().Select(e => e.GetGuid());
        paidFor.Should().Equal([first, second], "the guest rates the latest round once paid");
        (await GetBillAsync(guest, table.Id)).GetProperty("rounds").GetInt32().Should().Be(0);

        using var scope = Factory.Services.CreateScope();
        var db = Factory.CreateOwnerDbContext(scope);
        var orders = await db.Orders.IgnoreQueryFilters().Where(o => o.Id == first || o.Id == second).ToListAsync();
        orders.Should().OnlyContain(o => o.PaidAt != null);
        var payment = await db.Payments.IgnoreQueryFilters().SingleAsync(p => p.Id == paymentId);
        payment.Amount.Amount.Should().Be(total);
        payment.TipAmount.Amount.Should().Be(2.50m, "the tip is kept apart from the bill");
        var request = await db.TableServiceRequests.IgnoreQueryFilters()
            .SingleAsync(r => r.TableId == table.Id && r.Type == TableServiceRequestType.RequestBill);
        request.Status.Should().Be(TableServiceRequestStatus.Resolved);
        (await db.Tables.IgnoreQueryFilters().SingleAsync(t => t.Id == table.Id)).Status
            .Should().Be(TableStatus.Cleaning);
    }

    [Fact]
    public async Task EqualSplitBetweenThree_RoundsSharesUpAndTheLastPaysTheRest()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, quantity: 1);
        var guests = new[]
        {
            await Auth.GetTableSessionClientAsync(table.QrCode),
            await Auth.GetTableSessionClientAsync(table.QrCode),
            await Auth.GetTableSessionClientAsync(table.QrCode)
        };
        var total = (await GetBillAsync(guests[0], table.Id)).GetProperty("total").GetDecimal();
        var share = Math.Ceiling(total * 100 / 3) / 100;

        var paid = new List<decimal>();
        for (var i = 0; i < 3; i++)
        {
            var expected = i < 2 ? share : total - 2 * share;
            var started = await StartAsync(guests[i], table.Id,
                new { mode = "Equal", splitParts = 3, tipAmount = 0m, expectedAmount = expected, method = "Card" });
            started.GetProperty("amount").GetDecimal().Should().Be(expected);
            await SucceedAsync(started.GetProperty("paymentId").GetGuid(), expected);
            paid.Add(expected);
        }

        paid.Sum().Should().Be(total);
        var bill = await GetBillAsync(guests[0], table.Id);
        bill.GetProperty("rounds").GetInt32().Should().Be(0, "the third share settles the bill");
    }

    [Fact]
    public async Task EqualSplit_OnceStarted_KeepsItsNumberOfPeople()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, quantity: 2);
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);
        var total = (await GetBillAsync(guest, table.Id)).GetProperty("total").GetDecimal();
        var share = Math.Ceiling(total * 100 / 2) / 100;
        await StartAsync(guest, table.Id, new { mode = "Equal", splitParts = 2, tipAmount = 0m, expectedAmount = share, method = "Card" });

        var other = await Auth.GetTableSessionClientAsync(table.QrCode);
        var response = await other.PostAsJsonAsync($"/api/v1/tables/{table.Id}/bill/payments",
            new { mode = "Equal", splitParts = 4, tipAmount = 0m, expectedAmount = 1m, method = "Card" });

        await ShouldBeRefusedAsync(response, "bill.parts_locked");
    }

    [Fact]
    public async Task ByDish_TwoPhonesAtOnce_NeverPayTheSameDishTwice()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, quantity: 1, distinctProducts: 2);
        var alice = await Auth.GetTableSessionClientAsync(table.QrCode);
        var bob = await Auth.GetTableSessionClientAsync(table.QrCode);
        var lines = (await GetBillAsync(alice, table.Id)).GetProperty("lines").EnumerateArray().ToList();
        lines.Should().HaveCount(2);
        var dish = lines[0];
        var body = new
        {
            mode = "Items",
            orderItemIds = new[] { dish.GetProperty("orderItemId").GetGuid() },
            tipAmount = 0m,
            expectedAmount = dish.GetProperty("lineTotal").GetDecimal(),
            method = "Card"
        };

        var responses = await Task.WhenAll(
            alice.PostAsJsonAsync($"/api/v1/tables/{table.Id}/bill/payments", body),
            bob.PostAsJsonAsync($"/api/v1/tables/{table.Id}/bill/payments", body));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        await ShouldBeRefusedAsync(responses.Single(r => r.StatusCode != HttpStatusCode.OK), "bill.items_unavailable");

        var state = (await GetBillAsync(bob, table.Id)).GetProperty("lines").EnumerateArray()
            .Single(l => l.GetProperty("orderItemId").GetGuid() == dish.GetProperty("orderItemId").GetGuid())
            .GetProperty("state").GetString();
        state.Should().Be("Reserved", "the other phone shows the dish as being paid");

        var winner = await (responses.Single(r => r.StatusCode == HttpStatusCode.OK)).Content.ReadFromJsonAsync<JsonElement>();
        await SucceedAsync(winner.GetProperty("data").GetProperty("paymentId").GetGuid(), body.expectedAmount);

        var rest = lines[1];
        var bobStarted = await StartAsync(bob, table.Id, new
        {
            mode = "Items",
            orderItemIds = new[] { rest.GetProperty("orderItemId").GetGuid() },
            tipAmount = 1m,
            expectedAmount = rest.GetProperty("lineTotal").GetDecimal(),
            method = "Card"
        });
        await SucceedAsync(bobStarted.GetProperty("paymentId").GetGuid(), rest.GetProperty("lineTotal").GetDecimal() + 1m);

        (await GetBillAsync(alice, table.Id)).GetProperty("rounds").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task DeclinedCard_FailsThePaymentAndFreesThePart()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, quantity: 1);
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);
        var total = (await GetBillAsync(guest, table.Id)).GetProperty("total").GetDecimal();
        var started = await StartAsync(guest, table.Id, new { mode = "Full", tipAmount = 0m, expectedAmount = total, method = "Card" });
        var paymentId = started.GetProperty("paymentId").GetGuid();

        (await Factory.CreateClient().SendAsync(StripeWebhooks.IntentFailed(IntentOf(paymentId), Cents(total), "Your card was declined.")))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        (await PaymentStatusAsync(guest, paymentId)).Should().Be("Failed");
        var bill = await GetBillAsync(guest, table.Id);
        bill.GetProperty("remaining").GetDecimal().Should().Be(total);
        bill.GetProperty("rounds").GetInt32().Should().Be(1, "nothing was paid");

        var retry = await StartAsync(guest, table.Id, new { mode = "Full", tipAmount = 0m, expectedAmount = total, method = "Card" });
        retry.GetProperty("paymentId").GetGuid().Should().NotBe(paymentId);
    }

    [Fact]
    public async Task Cancel_CancelsTheIntentAndFreesThePart()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, quantity: 1);
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);
        var total = (await GetBillAsync(guest, table.Id)).GetProperty("total").GetDecimal();
        var paymentId = (await StartAsync(guest, table.Id, new { mode = "Full", tipAmount = 0m, expectedAmount = total, method = "Card" }))
            .GetProperty("paymentId").GetGuid();

        var other = await Auth.GetTableSessionClientAsync(table.QrCode);
        await ShouldBeRefusedAsync(
            await other.PostAsJsonAsync($"/api/v1/tables/{table.Id}/bill/payments",
                new { mode = "Full", tipAmount = 0m, expectedAmount = total, method = "Card" }),
            "bill.busy");

        (await guest.PostAsync($"/api/v1/payments/bill/{paymentId}/cancel", null)).StatusCode
            .Should().Be(HttpStatusCode.NoContent);

        Stripe.Cancelled.Should().Contain(IntentOf(paymentId));
        (await PaymentStatusAsync(guest, paymentId)).Should().Be("Cancelled");
        (await GetBillAsync(other, table.Id)).GetProperty("remaining").GetDecimal().Should().Be(total);
    }

    [Fact]
    public async Task AmountTheGuestDidNotSee_IsRefused()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, quantity: 1);
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);

        var response = await guest.PostAsJsonAsync($"/api/v1/tables/{table.Id}/bill/payments",
            new { mode = "Full", tipAmount = 0m, expectedAmount = 0.01m, method = "Card" });

        await ShouldBeRefusedAsync(response, "bill.amount_changed");
    }

    // Stripe cannot charge nothing, so the phone closes it, and it ends as at the till.
    [Fact]
    public async Task ABillOfNothing_IsClosedFromAGuestsPhone_WithoutRecordingAPayment()
    {
        var table = await FreshTableAsync();
        var orderId = await PlaceOrderAsync(table.Id, quantity: 1);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = Factory.CreateOwnerDbContext(scope);
            var order = await db.Orders.IgnoreQueryFilters().SingleAsync(o => o.Id == orderId);
            order.ApplyDiscount(order.Subtotal);
            await db.SaveChangesAsync();
        }
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);
        (await GetBillAsync(guest, table.Id)).GetProperty("total").GetDecimal().Should().Be(0m);

        (await guest.PostAsync($"/api/v1/tables/{table.Id}/bill/close", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await GetBillAsync(guest, table.Id)).GetProperty("rounds").GetInt32().Should().Be(0);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = Factory.CreateOwnerDbContext(scope);
            (await db.Orders.IgnoreQueryFilters().SingleAsync(o => o.Id == orderId)).PaidAt.Should().NotBeNull();
            (await db.Payments.IgnoreQueryFilters().AnyAsync(p => p.TableId == table.Id)).Should().BeFalse();
        }
        (await guest.PostAsync($"/api/v1/tables/{table.Id}/bill/close", null)).StatusCode
            .Should().Be(HttpStatusCode.UnprocessableEntity, "there is no open round left");
    }

    [Fact]
    public async Task ABillWithSomethingToPay_CannotBeClosedWithoutPaying_NorAnotherTablesBill()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, quantity: 1);
        var other = await FreshTableAsync(excluding: table.Id);
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);

        await ShouldBeRefusedAsync(await guest.PostAsync($"/api/v1/tables/{table.Id}/bill/close", null), "bill.amount_changed");
        (await guest.PostAsync($"/api/v1/tables/{other.Id}/bill/close", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await GetBillAsync(guest, table.Id)).GetProperty("rounds").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task BillOfAnotherTable_IsNotFound()
    {
        var table = await FreshTableAsync();
        var other = await FreshTableAsync(excluding: table.Id);
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);

        (await guest.GetAsync($"/api/v1/tables/{other.Id}/bill")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RoundStillCooking_StaysInTheKitchenAndClosesAsPaidWhenServed()
    {
        var table = await FreshTableAsync();
        var orderId = await PlaceOrderAsync(table.Id, quantity: 1);
        var owner = await Auth.GetOwnerClientAsync();
        await PatchStatusAsync(owner, orderId, OrderStatus.Confirmed);
        await PatchStatusAsync(owner, orderId, OrderStatus.Preparing);
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);
        var total = (await GetBillAsync(guest, table.Id)).GetProperty("total").GetDecimal();

        var paymentId = (await StartAsync(guest, table.Id, new { mode = "Full", tipAmount = 0m, expectedAmount = total, method = "Card" }))
            .GetProperty("paymentId").GetGuid();
        await SucceedAsync(paymentId, total);

        (await OrderStatusAsync(owner, orderId)).Should().Be("Preparing");
        (await TableStatusAsync(table.Id)).Should().Be(TableStatus.Occupied, "the guests are still waiting for their food");
        var summary = (await owner.GetFromJsonAsync<JsonElement>($"/api/v1/tables/{table.Id}/summary")).GetProperty("data");
        summary.GetProperty("orders").EnumerateArray()
            .Select(o => (o.GetProperty("id").GetGuid(), o.GetProperty("isPaid").GetBoolean()))
            .Should().Equal([(orderId, true)], "staff see the paid round until it is served");
        summary.GetProperty("total").GetDecimal().Should().Be(0m, "nothing is left to charge");

        await PatchStatusAsync(owner, orderId, OrderStatus.Ready);
        await PatchStatusAsync(owner, orderId, OrderStatus.Served);
        (await OrderStatusAsync(owner, orderId)).Should().Be("Paid");
        (await TableStatusAsync(table.Id)).Should().Be(TableStatus.Cleaning);
    }

    [Fact]
    public async Task ReceiptByEmail_IsSentOncePerCompletedPayment()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, quantity: 1);
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);
        var total = (await GetBillAsync(guest, table.Id)).GetProperty("total").GetDecimal();
        var paymentId = (await StartAsync(guest, table.Id, new { mode = "Full", tipAmount = 0m, expectedAmount = total, method = "Card" }))
            .GetProperty("paymentId").GetGuid();

        var early = await guest.PostAsJsonAsync($"/api/v1/payments/bill/{paymentId}/receipt", new { email = "guest@example.com" });
        early.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "there is no receipt before the payment completes");

        await SucceedAsync(paymentId, total);

        (await guest.PostAsJsonAsync($"/api/v1/payments/bill/{paymentId}/receipt", new { email = "guest@example.com" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedAsync(
            await guest.PostAsJsonAsync($"/api/v1/payments/bill/{paymentId}/receipt", new { email = "other@example.com" }),
            "receipt.already_sent");
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private FakeStripeGateway Stripe => Factory.Services.GetRequiredService<FakeStripeGateway>();

    private static string IntentOf(Guid paymentId) => $"pi_test_{paymentId:N}";

    private static long Cents(decimal amount) => (long)(amount * 100);

    private async Task SucceedAsync(Guid paymentId, decimal charged)
    {
        var response = await Factory.CreateClient().SendAsync(StripeWebhooks.IntentSucceeded(IntentOf(paymentId), Cents(charged)));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private async Task<(Guid Id, string QrCode)> FreshTableAsync(Guid? excluding = null)
    {
        using var scope = Factory.Services.CreateScope();
        var db = Factory.CreateOwnerDbContext(scope);
        var busy = await db.Orders.IgnoreQueryFilters()
            .Where(o => o.PaidAt == null && o.Status != OrderStatus.Paid && o.Status != OrderStatus.Cancelled)
            .Select(o => o.TableId)
            .ToListAsync();
        var table = await db.Tables.IgnoreQueryFilters()
            .Where(t => !busy.Contains(t.Id) && t.Id != excluding && t.Status != TableStatus.Reserved)
            .OrderBy(t => t.Name)
            .FirstAsync();
        return (table.Id, table.QrCode);
    }

    private async Task<Guid> PlaceOrderAsync(Guid tableId, int quantity, int distinctProducts = 1)
    {
        using var scope = Factory.Services.CreateScope();
        var db = Factory.CreateOwnerDbContext(scope);
        var table = await db.Tables.IgnoreQueryFilters().SingleAsync(t => t.Id == tableId);
        var products = await db.Products.IgnoreQueryFilters()
            .Where(p => p.RestaurantId == table.RestaurantId && p.IsAvailable && p.OptionGroups.Count == 0)
            .OrderBy(p => p.Name)
            .Take(distinctProducts)
            .Select(p => p.Id)
            .ToListAsync();

        var owner = await Auth.GetOwnerClientAsync();
        var response = await owner.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            customerId = (Guid?)null,
            items = products.Select(id => new { productId = id, quantity, notes = (string?)null }).ToArray(),
            notes = (string?)null,
            source = "Manual"
        });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return Guid.Parse(body.GetProperty("data").GetProperty("orderId").GetString()!);
    }

    private static async Task<JsonElement> GetBillAsync(HttpClient guest, Guid tableId)
    {
        var response = await guest.GetAsync($"/api/v1/tables/{tableId}/bill");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
    }

    private static async Task<JsonElement> StartAsync(HttpClient guest, Guid tableId, object body)
    {
        var response = await guest.PostAsJsonAsync($"/api/v1/tables/{tableId}/bill/payments", body);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
    }

    private static async Task<string> PaymentStatusAsync(HttpClient guest, Guid paymentId)
    {
        var response = await guest.GetAsync($"/api/v1/payments/bill/{paymentId}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("status").GetString()!;
    }

    private async Task ServeAsync(params Guid[] orderIds)
    {
        var owner = await Auth.GetOwnerClientAsync();
        foreach (var orderId in orderIds)
            foreach (var status in new[] { OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Served })
                await PatchStatusAsync(owner, orderId, status);
    }

    private async Task<TableStatus> TableStatusAsync(Guid tableId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = Factory.CreateOwnerDbContext(scope);
        return (await db.Tables.IgnoreQueryFilters().SingleAsync(t => t.Id == tableId)).Status;
    }

    private static async Task<string> OrderStatusAsync(HttpClient staff, Guid orderId)
    {
        var body = await staff.GetFromJsonAsync<JsonElement>($"/api/v1/orders/{orderId}");
        return body.GetProperty("data").GetProperty("status").GetString()!;
    }

    private static async Task PatchStatusAsync(HttpClient client, Guid orderId, OrderStatus status)
    {
        var response = await client.PatchAsJsonAsync($"/api/v1/orders/{orderId}/status",
            new { status = status.ToString(), note = (string?)null });
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errors")[0].GetString().Should().Be(code);
    }
}
