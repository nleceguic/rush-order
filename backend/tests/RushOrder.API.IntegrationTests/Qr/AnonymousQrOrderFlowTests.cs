using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using RushOrder.API.IntegrationTests.Infrastructure;

namespace RushOrder.API.IntegrationTests.Qr;

public sealed class AnonymousQrOrderFlowTests : RlsIntegrationTestBase
{
    public AnonymousQrOrderFlowTests(RlsApiFactory factory) : base(factory) { }

    [Fact]
    public async Task GuestWithoutAccount_ScansQr_ReadsMenu_PlacesOrder_AddsRound_AndTracksIt()
    {
        var anonymous = Factory.CreateClient();

        var qrResponse = await anonymous.GetAsync($"/api/v1/qr/{SeededQrCode}");
        await ShouldBeAsync(qrResponse, HttpStatusCode.OK, "resolving the table QR");
        var table = (await qrResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var tableId = table.GetProperty("tableId").GetGuid();
        var guest = ClientWithToken(table.GetProperty("sessionToken").GetString()!);

        var menuResponse = await anonymous.GetAsync($"/api/v1/menu/public/{SeededQrCode}");
        await ShouldBeAsync(menuResponse, HttpStatusCode.OK, "loading the public menu");
        var productIds = (await menuResponse.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("categories").EnumerateArray()
            .SelectMany(c => c.GetProperty("products").EnumerateArray())
            .Where(p => p.GetProperty("isAvailable").GetBoolean() && p.GetProperty("optionGroups").GetArrayLength() == 0)
            .Select(p => p.GetProperty("id").GetGuid())
            .Take(2)
            .ToList();

        var orderResponse = await guest.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            customerId = (Guid?)null,
            items = new[] { new { productId = productIds[0], quantity = 1, notes = (string?)null } },
            notes = (string?)null,
            source = "QR"
        });
        await ShouldBeAsync(orderResponse, HttpStatusCode.Created, "placing the order");
        var orderId = (await orderResponse.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("orderId").GetGuid();

        var roundResponse = await guest.PostAsJsonAsync($"/api/v1/orders/{orderId}/items", new
        {
            productId = productIds[1],
            quantity = 2,
            notes = (string?)null
        });
        await ShouldBeAsync(roundResponse, HttpStatusCode.NoContent, "adding a second round");

        var statusResponse = await guest.GetAsync($"/api/v1/orders/{orderId}");
        await ShouldBeAsync(statusResponse, HttpStatusCode.OK, "reading the order status");
        var order = (await statusResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        order.GetProperty("tableId").GetGuid().Should().Be(tableId);
        order.GetProperty("status").GetString().Should().Be("Pending");
        order.GetProperty("items").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task EachRound_IsANewOrderOnTheTable_AndTheTableListsAllOpenRounds()
    {
        var anonymous = Factory.CreateClient();
        var table = (await (await anonymous.GetAsync($"/api/v1/qr/{SeededQrCode}"))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var tableId = table.GetProperty("tableId").GetGuid();
        var guest = ClientWithToken(table.GetProperty("sessionToken").GetString()!);
        var productId = (await (await anonymous.GetAsync($"/api/v1/menu/public/{SeededQrCode}"))
                .Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("categories").EnumerateArray()
            .SelectMany(c => c.GetProperty("products").EnumerateArray())
            .First(p => p.GetProperty("isAvailable").GetBoolean() && p.GetProperty("optionGroups").GetArrayLength() == 0)
            .GetProperty("id").GetGuid();

        var before = await ActiveOrdersAsync(guest, tableId);

        var first = await PlaceAsync(guest, tableId, productId, 1);
        var second = await PlaceAsync(guest, tableId, productId, 2);

        var after = await ActiveOrdersAsync(guest, tableId);
        after.Should().HaveCount(before.Count + 2);
        var rounds = after.Skip(before.Count).ToList();
        rounds.Select(o => o.GetProperty("id").GetGuid()).Should().Equal(first, second);
        rounds[1].GetProperty("items")[0].GetProperty("quantity").GetInt32().Should().Be(2);
        rounds[1].TryGetProperty("customerId", out _).Should().BeFalse("guests at a table do not see who ordered");
    }

    private static async Task<Guid> PlaceAsync(HttpClient guest, Guid tableId, Guid productId, int quantity)
    {
        var response = await guest.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            customerId = (Guid?)null,
            items = new[] { new { productId, quantity, notes = (string?)null } },
            notes = (string?)null,
            source = "QR"
        });
        await ShouldBeAsync(response, HttpStatusCode.Created, "placing a round");
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("orderId").GetGuid();
    }

    private static async Task<List<JsonElement>> ActiveOrdersAsync(HttpClient guest, Guid tableId)
    {
        var response = await guest.GetAsync($"/api/v1/tables/{tableId}/orders/active");
        await ShouldBeAsync(response, HttpStatusCode.OK, "reading the table's open orders");
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").EnumerateArray().ToList();
    }

    private static async Task ShouldBeAsync(HttpResponseMessage response, HttpStatusCode expected, string step)
    {
        if (response.StatusCode == expected) return;

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(expected, $"{step} should succeed, but the API answered: {body}");
    }
}
