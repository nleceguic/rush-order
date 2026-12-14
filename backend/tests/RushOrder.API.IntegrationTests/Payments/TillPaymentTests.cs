using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.Payments;

/// <summary>Staff charging a table at the till, and the orders board they do it from.</summary>
public sealed class TillPaymentTests : IntegrationTestBase
{
    public TillPaymentTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task WholeBill_InCashWithATip_PaysEveryRoundClosesTheRequestAndLeavesTheTableForCleaning()
    {
        var table = await FreshTableAsync();
        var first = await PlaceOrderAsync(table.Id, 2);
        var second = await PlaceOrderAsync(table.Id, 1);
        await ServeAsync(first, second);
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);
        (await guest.PostAsJsonAsync("/api/v1/service-requests", new { tableId = table.Id, type = "RequestBill" }))
            .EnsureSuccessStatusCode();
        var waiter = await Auth.GetWaiterClientAsync();
        var bill = await BillAsync(waiter, table.Id);
        var total = bill.GetProperty("total").GetDecimal();

        var paid = await ChargeAsync(waiter, table.Id, Full(total, tip: 2.50m, method: "Cash"));

        paid.GetProperty("chargedAmount").GetDecimal().Should().Be(total + 2.50m);
        paid.GetProperty("isSettled").GetBoolean().Should().BeTrue();
        paid.GetProperty("remaining").GetDecimal().Should().Be(0);

        await InDatabaseAsync(async db =>
        {
            var orders = await db.Orders.IgnoreQueryFilters().Where(o => o.Id == first || o.Id == second).ToListAsync();
            orders.Should().OnlyContain(o => o.PaidAt != null);
            var payment = await db.Payments.IgnoreQueryFilters().SingleAsync(p => p.TableId == table.Id);
            payment.Amount.Amount.Should().Be(orders.Sum(o => o.Total.Amount), "the till matches the orders");
            payment.TipAmount.Amount.Should().Be(2.50m);
            payment.TakenByUserId.Should().Be(
                (await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Email.Value == TestConstants.WaiterEmail)).Id,
                "the till keeps who took the money");
            (payment.Method, payment.Status, payment.Provider).Should()
                .Be((PaymentMethod.Cash, PaymentStatus.Completed, Payment.TillProvider));
            bill.GetProperty("taxAmount").GetDecimal().Should().Be(orders.Sum(o => o.TaxAmount.Amount));
            bill.GetProperty("taxRate").GetDecimal().Should().Be(orders[0].TaxRate);
            (await db.TableServiceRequests.IgnoreQueryFilters().SingleAsync(r => r.TableId == table.Id)).Status
                .Should().Be(TableServiceRequestStatus.Resolved);
            (await db.Tables.IgnoreQueryFilters().SingleAsync(t => t.Id == table.Id)).Status.Should().Be(TableStatus.Cleaning);
        });
    }

    [Fact]
    public async Task ABillOfNothing_IsClosedWithoutRecordingAPayment()
    {
        var table = await FreshTableAsync();
        var orderId = await PlaceOrderAsync(table.Id, 1);
        await InDatabaseAsync(async db =>
        {
            var order = await db.Orders.IgnoreQueryFilters().SingleAsync(o => o.Id == orderId);
            order.ApplyDiscount(order.Subtotal);
            await db.SaveChangesAsync();
        });
        var waiter = await Auth.GetWaiterClientAsync();
        var bill = await BillAsync(waiter, table.Id);
        (bill.GetProperty("total").GetDecimal(), bill.GetProperty("isSettled").GetBoolean()).Should().Be((0m, false));

        var closed = await ChargeAsync(waiter, table.Id, Full(0m));

        closed.GetProperty("isSettled").GetBoolean().Should().BeTrue();
        await InDatabaseAsync(async db =>
        {
            (await db.Orders.IgnoreQueryFilters().SingleAsync(o => o.Id == orderId)).PaidAt.Should().NotBeNull();
            (await db.Payments.IgnoreQueryFilters().AnyAsync(p => p.TableId == table.Id)).Should().BeFalse();
        });
    }

    [Fact]
    public async Task EqualShares_AddUpToTheBillToTheCent()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, 1);
        var waiter = await Auth.GetWaiterClientAsync();
        var total = (await BillAsync(waiter, table.Id)).GetProperty("total").GetDecimal();
        var share = Math.Ceiling(total * 100 / 3) / 100;

        for (var i = 0; i < 3; i++)
        {
            var amount = i < 2 ? share : total - 2 * share;
            var paid = await ChargeAsync(waiter, table.Id, new
            {
                requestId = Guid.NewGuid(), mode = "Equal", splitParts = 3, tipAmount = 0m, expectedAmount = amount, method = "Card",
            });
            paid.GetProperty("isSettled").GetBoolean().Should().Be(i == 2);
        }

        await InDatabaseAsync(async db =>
            (await db.Payments.IgnoreQueryFilters().Where(p => p.TableId == table.Id).ToListAsync())
                .Sum(p => p.Amount.Amount).Should().Be(total));
    }

    [Fact]
    public async Task ByDish_ChargesOnlyTheChosenDishes_AndTheRestAfterwards()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, 2, distinctProducts: 2);
        var waiter = await Auth.GetWaiterClientAsync();
        var bill = await BillAsync(waiter, table.Id);
        var dish = bill.GetProperty("lines")[0];
        var price = dish.GetProperty("lineTotal").GetDecimal();

        var paid = await ChargeAsync(waiter, table.Id, new
        {
            requestId = Guid.NewGuid(), mode = "Items", orderItemIds = new[] { dish.GetProperty("orderItemId").GetGuid() },
            tipAmount = 0m, expectedAmount = price, method = "Card",
        });

        var rest = bill.GetProperty("total").GetDecimal() - price;
        paid.GetProperty("remaining").GetDecimal().Should().Be(rest);
        (await ChargeAsync(waiter, table.Id, Full(rest))).GetProperty("isSettled").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task SameRequestTwice_ChargesOnce()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, 1);
        var waiter = await Auth.GetWaiterClientAsync();
        var total = (await BillAsync(waiter, table.Id)).GetProperty("total").GetDecimal();
        var share = Math.Ceiling(total * 100 / 2) / 100;
        var body = new
        {
            requestId = Guid.NewGuid(), mode = "Equal", splitParts = 2, tipAmount = 0m, expectedAmount = share, method = "Cash",
        };

        var once = await ChargeAsync(waiter, table.Id, body);
        var again = await ChargeAsync(waiter, table.Id, body);

        again.GetProperty("paymentId").GetGuid().Should().Be(once.GetProperty("paymentId").GetGuid());
        again.GetProperty("isSettled").GetBoolean().Should().BeFalse();
        again.GetProperty("remaining").GetDecimal().Should().Be(total - share);

        var last = new { requestId = Guid.NewGuid(), mode = "Equal", splitParts = 2, tipAmount = 0m, expectedAmount = total - share, method = "Cash" };
        (await ChargeAsync(waiter, table.Id, last)).GetProperty("isSettled").GetBoolean().Should().BeTrue();
        (await ChargeAsync(waiter, table.Id, last)).GetProperty("isSettled").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task AmountThatChanged_IsRefused_AndKitchenAndGuestsCannotCharge()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, 1);
        var url = $"/api/v1/tables/{table.Id}/bill/till-payments";

        await ShouldBeRefusedAsync(await (await Auth.GetWaiterClientAsync()).PostAsJsonAsync(url, Full(0.01m)), "bill.amount_changed");
        (await (await Auth.GetKitchenClientAsync()).PostAsJsonAsync(url, Full(0.01m))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await (await Auth.GetTableSessionClientAsync(table.QrCode)).PostAsJsonAsync(url, Full(0.01m)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PhonePayingRightNow_BlocksChargingEverything()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, 1);
        var waiter = await Auth.GetWaiterClientAsync();
        var total = (await BillAsync(waiter, table.Id)).GetProperty("total").GetDecimal();
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);
        (await guest.PostAsJsonAsync($"/api/v1/tables/{table.Id}/bill/payments",
            new { mode = "Full", tipAmount = 0m, expectedAmount = total, method = "Card" })).EnsureSuccessStatusCode();

        await ShouldBeRefusedAsync(
            await waiter.PostAsJsonAsync($"/api/v1/tables/{table.Id}/bill/till-payments", Full(total)), "bill.busy");
    }

    [Fact]
    public async Task OrderWithPayments_CanNeitherLoseDishesNorBeCancelled()
    {
        var table = await FreshTableAsync();
        var orderId = await PlaceOrderAsync(table.Id, 2, distinctProducts: 2);
        var owner = await Auth.GetOwnerClientAsync();
        var line = (await BillAsync(owner, table.Id)).GetProperty("lines")[0];
        var itemId = line.GetProperty("orderItemId").GetGuid();
        await ChargeAsync(owner, table.Id, new
        {
            requestId = Guid.NewGuid(), mode = "Items", orderItemIds = new[] { itemId }, tipAmount = 0m,
            expectedAmount = line.GetProperty("lineTotal").GetDecimal(), method = "Cash",
        });

        await ShouldBeRefusedAsync(await owner.DeleteAsync($"/api/v1/orders/{orderId}/items/{itemId}"), "order.has_payments");
        await ShouldBeRefusedAsync(
            await owner.PostAsJsonAsync($"/api/v1/orders/{orderId}/cancel", new { reason = "Se van" }), "order.has_payments");
        await ShouldBeRefusedAsync(
            await owner.PatchAsJsonAsync($"/api/v1/orders/{orderId}/status", new { status = "Cancelled", note = "Se van" }),
            "order.has_payments");
    }

    [Fact]
    public async Task Waiter_RemovesDishesWhileNew_ButNotTheLastOne_AndCannotCancel()
    {
        var table = await FreshTableAsync();
        var orderId = await PlaceOrderAsync(table.Id, 1, distinctProducts: 2);
        var waiter = await Auth.GetWaiterClientAsync();
        var items = (await waiter.GetFromJsonAsync<JsonElement>($"/api/v1/orders/{orderId}"))
            .GetProperty("data").GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();

        (await waiter.DeleteAsync($"/api/v1/orders/{orderId}/items/{items[0]}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var left = (await waiter.GetFromJsonAsync<JsonElement>($"/api/v1/orders/{orderId}")).GetProperty("data");
        left.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(items[1]);
        left.GetProperty("total").GetDecimal().Should().Be(left.GetProperty("items")[0].GetProperty("lineTotal").GetDecimal());
        await ShouldBeRefusedAsync(await waiter.DeleteAsync($"/api/v1/orders/{orderId}/items/{items[1]}"), "order.last_item");
        (await waiter.PostAsJsonAsync($"/api/v1/orders/{orderId}/cancel", new { reason = "Error" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await waiter.PatchAsJsonAsync($"/api/v1/orders/{orderId}/status", new { status = "Cancelled", note = "Error" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Refund_OfATillPayment_DoesNotAskStripe()
    {
        var table = await FreshTableAsync();
        await PlaceOrderAsync(table.Id, 1);
        var owner = await Auth.GetOwnerClientAsync();
        var total = (await BillAsync(owner, table.Id)).GetProperty("total").GetDecimal();
        var paid = await ChargeAsync(owner, table.Id, Full(total));

        var response = await owner.PostAsJsonAsync(
            $"/api/v1/payments/{paid.GetProperty("paymentId").GetGuid()}/refund", new { reason = "Error" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("status").GetString()
            .Should().Be("Refunded");
    }

    [Fact]
    public async Task Board_ListsAnOpenOrderWithItsDishes_AndDropsItOncePaid()
    {
        var table = await FreshTableAsync();
        var orderId = await PlaceOrderAsync(table.Id, 2);
        var waiter = await Auth.GetWaiterClientAsync();

        var order = await OnBoardAsync(waiter, table.RestaurantId, orderId);
        order!.Value.GetProperty("status").GetString().Should().Be("Pending");
        order.Value.GetProperty("source").GetString().Should().Be("Manual");
        order.Value.GetProperty("items")[0].GetProperty("quantity").GetInt32().Should().Be(2);
        order.Value.GetProperty("isPaid").GetBoolean().Should().BeFalse();

        await ChargeAsync(waiter, table.Id, Full(order.Value.GetProperty("total").GetDecimal()));
        (await OnBoardAsync(waiter, table.RestaurantId, orderId))!.Value.GetProperty("isPaid").GetBoolean()
            .Should().BeTrue("the kitchen still owes it");

        foreach (var status in new[] { "Confirmed", "Preparing", "Ready", "Served" })
            (await waiter.PatchAsJsonAsync($"/api/v1/orders/{orderId}/status", new { status, note = (string?)null }))
                .EnsureSuccessStatusCode();
        (await OnBoardAsync(waiter, table.RestaurantId, orderId)).Should().BeNull();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static object Full(decimal amount, decimal tip = 0, string method = "Card") => new
    {
        requestId = Guid.NewGuid(), mode = "Full", tipAmount = tip, expectedAmount = amount, method,
    };

    private static async Task<JsonElement?> OnBoardAsync(HttpClient staff, Guid restaurantId, Guid orderId)
    {
        var board = await staff.GetFromJsonAsync<JsonElement>($"/api/v1/orders/board?restaurantId={restaurantId}");
        return board.GetProperty("data").GetProperty("orders").EnumerateArray()
            .Where(o => o.GetProperty("id").GetGuid() == orderId)
            .Select(o => (JsonElement?)o)
            .SingleOrDefault();
    }

    private static async Task<JsonElement> BillAsync(HttpClient client, Guid tableId) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/v1/tables/{tableId}/bill")).GetProperty("data");

    private static async Task<JsonElement> ChargeAsync(HttpClient staff, Guid tableId, object body)
    {
        var response = await staff.PostAsJsonAsync($"/api/v1/tables/{tableId}/bill/till-payments", body);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
    }

    private async Task InDatabaseAsync(Func<AppDbContext, Task> check)
    {
        using var scope = Factory.Services.CreateScope();
        await check(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task ServeAsync(params Guid[] orderIds)
    {
        var owner = await Auth.GetOwnerClientAsync();
        foreach (var orderId in orderIds)
            foreach (var status in new[] { OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Served })
                (await owner.PatchAsJsonAsync($"/api/v1/orders/{orderId}/status", new { status = status.ToString(), note = (string?)null }))
                    .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    private async Task<Table> FreshTableAsync()
    {
        Table? table = null;
        await InDatabaseAsync(async db =>
        {
            var busy = await db.Orders.IgnoreQueryFilters()
                .Where(o => o.PaidAt == null && o.Status != OrderStatus.Paid && o.Status != OrderStatus.Cancelled)
                .Select(o => o.TableId)
                .ToListAsync();
            table = await db.Tables.IgnoreQueryFilters()
                .Where(t => !busy.Contains(t.Id) && t.Status == TableStatus.Free)
                .OrderBy(t => t.Name)
                .FirstAsync();
        });
        return table!;
    }

    private async Task<Guid> PlaceOrderAsync(Guid tableId, int quantity, int distinctProducts = 1)
    {
        List<Guid> products = [];
        await InDatabaseAsync(async db =>
        {
            var table = await db.Tables.IgnoreQueryFilters().SingleAsync(t => t.Id == tableId);
            products = await db.Products.IgnoreQueryFilters()
                .Where(p => p.RestaurantId == table.RestaurantId && p.IsAvailable && p.OptionGroups.Count == 0)
                .OrderBy(p => p.Name)
                .Take(distinctProducts)
                .Select(p => p.Id)
                .ToListAsync();
        });

        var response = await (await Auth.GetOwnerClientAsync()).PostAsJsonAsync("/api/v1/orders", new
        {
            tableId, items = products.Select(id => new { productId = id, quantity }).ToArray(), source = "Manual",
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("orderId").GetGuid();
    }

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors")[0].GetString().Should().Be(code);
    }
}
