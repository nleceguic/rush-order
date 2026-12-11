using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Enums;

namespace RushOrder.API.IntegrationTests.Payments;

/// <summary>Numbered tickets and orders sent twice, with Row-Level Security enforced.</summary>
public sealed class TicketTests : RlsIntegrationTestBase
{
    public TicketTests(RlsApiFactory factory) : base(factory) { }

    [Fact]
    public async Task TablesChargedAtTheSameTime_AreNumberedInARow()
    {
        var waiter = await SignInAsync("waiter@demo.com");
        var tables = await FreeTablesAsync(6);
        foreach (var table in tables) await OrderAsync(waiter, table, Guid.NewGuid());

        var charges = await Task.WhenAll(tables.Select(t => ChargeAllAsync(waiter, t)));

        charges.Select(c => Sequence(c.GetProperty("ticketNumber").GetString()!)).Order().Should().Equal(1, 2, 3, 4, 5, 6);
    }

    [Fact]
    public async Task ARefusedCharge_LeavesNoGap_AndARepeatedOneKeepsItsNumber()
    {
        var waiter = await SignInAsync("waiter@demo.com");
        var tables = await FreeTablesAsync(2);
        foreach (var table in tables) await OrderAsync(waiter, table, Guid.NewGuid());
        var requestId = Guid.NewGuid();

        var first = await ChargeAllAsync(waiter, tables[0], requestId);
        (await waiter.PostAsJsonAsync($"/api/v1/tables/{tables[1]}/bill/till-payments", Charge(0.01m, Guid.NewGuid())))
            .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var again = await Data(await waiter.PostAsJsonAsync(
            $"/api/v1/tables/{tables[0]}/bill/till-payments", Charge(first.GetProperty("amount").GetDecimal(), requestId)));
        var second = await ChargeAllAsync(waiter, tables[1]);

        again.GetProperty("ticketNumber").GetString().Should().Be(first.GetProperty("ticketNumber").GetString());
        Sequence(second.GetProperty("ticketNumber").GetString()!).Should().Be(2);
    }

    [Fact]
    public async Task TheTicket_HasTheIssuerTheDishesAndTheTaxWithoutTheTip_AndAPdf()
    {
        var waiter = await SignInAsync("waiter@demo.com");
        var table = (await FreeTablesAsync(1))[0];
        await OrderAsync(waiter, table, Guid.NewGuid());

        var charge = await ChargeAllAsync(waiter, table, tip: 3m);
        var url = $"/api/v1/payments/{charge.GetProperty("paymentId").GetGuid()}/ticket";
        var ticket = await Data(await waiter.GetAsync(url));

        var amount = charge.GetProperty("amount").GetDecimal();
        var issuer = ticket.GetProperty("ticket");
        issuer.GetProperty("taxId").GetString().Should().Be("B12345674");
        issuer.GetProperty("number").GetString().Should().MatchRegex(@"^T-\d{4}-000001$");
        ticket.GetProperty("items").GetArrayLength().Should().Be(1);
        ticket.GetProperty("total").GetDecimal().Should().Be(amount + 3m);
        (ticket.GetProperty("taxableBase").GetDecimal() + ticket.GetProperty("taxAmount").GetDecimal()).Should().Be(amount);
        ticket.GetProperty("taxAmount").GetDecimal()
            .Should().Be(Math.Round(amount * 0.10m / 1.10m, 2, MidpointRounding.AwayFromZero));

        var pdf = await waiter.GetAsync(url + ".pdf");
        pdf.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        (await pdf.Content.ReadAsByteArrayAsync()).Take(4).Should().Equal("%PDF"u8.ToArray());
    }

    [Fact]
    public async Task WithoutFiscalData_ItChargesWithNoTicket_AndOnlyTheOwnerCanFillItIn()
    {
        var restaurantId = await AsOwnerAsync(async db =>
        {
            await db.Database.ExecuteSqlRawAsync("UPDATE restaurants SET \"TaxId\" = NULL");
            return (await db.Restaurants.IgnoreQueryFilters().SingleAsync()).Id;
        });
        var waiter = await SignInAsync("waiter@demo.com");
        var table = (await FreeTablesAsync(1))[0];
        await OrderAsync(waiter, table, Guid.NewGuid());

        var charge = await ChargeAllAsync(waiter, table);

        charge.GetProperty("isSettled").GetBoolean().Should().BeTrue();
        charge.GetProperty("ticketNumber").ValueKind.Should().Be(JsonValueKind.Null);
        (await waiter.GetAsync($"/api/v1/payments/{charge.GetProperty("paymentId").GetGuid()}/ticket"))
            .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        var url = $"/api/v1/restaurants/{restaurantId}/fiscal";
        var manager = await SignInAsync("manager@demo.com");
        (await manager.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
        var data = new { legalName = "Bar, S.L.", taxId = "b-12345674", fiscalAddress = "Calle 1" };
        (await manager.PutAsJsonAsync(url, data)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var owner = await SignInAsync("owner@demo.com");
        (await owner.PutAsJsonAsync(url, data with { taxId = "B12345678" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Data(await owner.PutAsJsonAsync(url, data))).GetProperty("taxId").GetString().Should().Be("B12345674");
    }

    [Fact]
    public async Task TheSameOrderSentTwice_EvenAtOnce_IsPlacedOnce()
    {
        var waiter = await SignInAsync("waiter@demo.com");
        var table = (await FreeTablesAsync(1))[0];
        var requestId = Guid.NewGuid();

        var ids = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => OrderAsync(waiter, table, requestId)));

        ids.Distinct().Should().ContainSingle();
        (await AsOwnerAsync(db => db.Orders.IgnoreQueryFilters().CountAsync(o => o.ClientRequestId == requestId))).Should().Be(1);
    }

    [Fact]
    public async Task EveryDishComesWithItsOptions_AndATerminalCanBeRenamed()
    {
        var restaurantId = await AsOwnerAsync(async db => (await db.Restaurants.IgnoreQueryFilters().SingleAsync()).Id);
        var waiter = await SignInAsync("waiter@demo.com");

        var dishes = await Data(await waiter.GetAsync($"/api/v1/menu/products/details?restaurantId={restaurantId}"));

        dishes.EnumerateArray().Should().Contain(d => d.GetProperty("optionGroups").GetArrayLength() > 0);

        var owner = await SignInAsync("owner@demo.com");
        var paired = await Data(await owner.PostAsJsonAsync("/api/v1/terminals", new { restaurantId, name = "Barra" }));
        var id = paired.GetProperty("terminal").GetProperty("id").GetGuid();
        (await waiter.PatchAsJsonAsync($"/api/v1/terminals/{id}", new { name = "Caja" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Data(await owner.PatchAsJsonAsync($"/api/v1/terminals/{id}", new { name = "Caja" })))
            .GetProperty("name").GetString().Should().Be("Caja");
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static int Sequence(string number) => int.Parse(number[^6..]);

    private static object Charge(decimal amount, Guid requestId, decimal tip = 0) =>
        new { requestId, mode = "Full", tipAmount = tip, expectedAmount = amount, method = "Cash" };

    private static async Task<JsonElement> ChargeAllAsync(HttpClient staff, Guid tableId, Guid? requestId = null, decimal tip = 0)
    {
        var bill = await Data(await staff.GetAsync($"/api/v1/tables/{tableId}/bill"));
        return await Data(await staff.PostAsJsonAsync(
            $"/api/v1/tables/{tableId}/bill/till-payments",
            Charge(bill.GetProperty("total").GetDecimal(), requestId ?? Guid.NewGuid(), tip)));
    }

    private async Task<Guid> OrderAsync(HttpClient staff, Guid tableId, Guid requestId)
    {
        var productId = await AsOwnerAsync(db => db.Products.IgnoreQueryFilters()
            .Where(p => p.IsAvailable && p.OptionGroups.Count == 0).OrderBy(p => p.Name).Select(p => p.Id).FirstAsync());
        var placed = await Data(await staff.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId, items = new[] { new { productId, quantity = 2 } }, source = "Manual", requestId,
        }));
        return placed.GetProperty("orderId").GetGuid();
    }

    private Task<List<Guid>> FreeTablesAsync(int count) => AsOwnerAsync(async db =>
    {
        var busy = await db.Orders.IgnoreQueryFilters().Where(o => o.PaidAt == null).Select(o => o.TableId).ToListAsync();
        var free = await db.Tables.IgnoreQueryFilters()
            .Where(t => t.Status == TableStatus.Free && !busy.Contains(t.Id))
            .OrderBy(t => t.Name).Take(count).Select(t => t.Id).ToListAsync();
        free.Should().HaveCount(count);
        return free;
    });

    private async Task<HttpClient> SignInAsync(string email)
    {
        // Signing in has no tenant yet, which Row-Level Security refuses; the token is made directly.
        var user = await AsOwnerAsync(db => db.Users.IgnoreQueryFilters().SingleAsync(u => u.Email.Value == email));
        return ClientWithToken(Factory.Services.GetRequiredService<IJwtTokenService>().GenerateAccessToken(user, user.TenantId).Token);
    }

    private static async Task<JsonElement> Data(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
    }
}
