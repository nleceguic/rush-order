using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Security;
using RushOrder.Domain.Entities;
using RushOrder.Infrastructure.Settings;

namespace RushOrder.API.IntegrationTests.Qr;

public sealed class QrSessionSecurityTests : RlsIntegrationTestBase
{
    public QrSessionSecurityTests(RlsApiFactory factory) : base(factory) { }

    [Fact]
    public async Task PlacingOrder_WithoutSessionToken_Returns401WithTokenMissing()
    {
        var (tableId, productId) = await GetSeededTableAsync(SeededQrCode);

        var response = await Factory.CreateClient().PostAsJsonAsync("/api/v1/orders", OrderBody(tableId, productId));

        await ShouldBeUnauthorizedWithAsync(response, AuthErrorCodes.TokenMissing);
    }

    [Fact]
    public async Task SessionFromAnotherTable_CannotOrderForThisTable_NorReadItsOrders()
    {
        var (tableId, productId) = await GetSeededTableAsync(SeededQrCode);
        var otherQrCode = await AsOwnerAsync(db => db.Tables.IgnoreQueryFilters().Where(t => t.QrCode != SeededQrCode)
            .Select(t => t.QrCode).FirstAsync());

        var guest = ClientWithToken(await OpenSessionAsync(SeededQrCode));
        var orderId = await PlaceOrderAsync(guest, tableId, productId);
        var otherGuest = ClientWithToken(await OpenSessionAsync(otherQrCode));

        var orderResponse = await otherGuest.PostAsJsonAsync("/api/v1/orders", OrderBody(tableId, productId));
        orderResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var readResponse = await otherGuest.GetAsync($"/api/v1/orders/{orderId}");
        readResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var roundResponse = await otherGuest.PostAsJsonAsync($"/api/v1/orders/{orderId}/items",
            new { productId, quantity = 1, notes = (string?)null });
        roundResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var billResponse = await otherGuest.GetAsync($"/api/v1/tables/{tableId}/bill");
        billResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var payResponse = await otherGuest.PostAsJsonAsync($"/api/v1/tables/{tableId}/bill/payments",
            new { mode = "Full", tipAmount = 0m, expectedAmount = 1m, method = "Card" });
        payResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var tableOrdersResponse = await otherGuest.GetAsync($"/api/v1/tables/{tableId}/orders/active");
        tableOrdersResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SessionFromAnotherTenant_CannotOrderForThisTenant_NorReadItsOrders()
    {
        var (tableId, productId) = await GetSeededTableAsync(SeededQrCode);
        var guest = ClientWithToken(await OpenSessionAsync(SeededQrCode));
        var orderId = await PlaceOrderAsync(guest, tableId, productId);

        var foreignGuest = ClientWithToken(await OpenSessionAsync(await CreateTenantWithTableAsync()));

        var orderResponse = await foreignGuest.PostAsJsonAsync("/api/v1/orders", OrderBody(tableId, productId));
        orderResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var readResponse = await foreignGuest.GetAsync($"/api/v1/orders/{orderId}");
        readResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var billResponse = await foreignGuest.GetAsync($"/api/v1/tables/{tableId}/bill");
        billResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ExpiredSessionToken_Returns401WithTokenExpired()
    {
        var (tableId, productId) = await GetSeededTableAsync(SeededQrCode);
        var table = await AsOwnerAsync(db => db.Tables.IgnoreQueryFilters().FirstAsync(t => t.Id == tableId));

        var guest = ClientWithToken(SignExpiredSessionToken(table));
        var response = await guest.PostAsJsonAsync("/api/v1/orders", OrderBody(tableId, productId));

        await ShouldBeUnauthorizedWithAsync(response, AuthErrorCodes.TokenExpired);
    }

    [Fact]
    public async Task RegeneratingQrCode_RevokesSessionsIssuedForTheOldCode()
    {
        var (tableId, productId) = await GetSeededTableAsync(SeededQrCode);
        var guest = ClientWithToken(await OpenSessionAsync(SeededQrCode));

        await AsOwnerAsync(async db =>
        {
            var table = await db.Tables.IgnoreQueryFilters().FirstAsync(t => t.Id == tableId);
            table.SetQrCode("REGENERATED01", "https://menu.rushorder.app/t/REGENERATED01");
            return await db.SaveChangesAsync();
        });

        var orderResponse = await guest.PostAsJsonAsync("/api/v1/orders", OrderBody(tableId, productId));
        await ShouldBeUnauthorizedWithAsync(orderResponse, AuthErrorCodes.QrSessionRevoked);

        var oldQrResponse = await Factory.CreateClient().GetAsync($"/api/v1/qr/{SeededQrCode}");
        oldQrResponse.StatusCode.Should().Be(HttpStatusCode.NotFound, "the old code no longer opens a session");

        var newGuest = ClientWithToken(await OpenSessionAsync("REGENERATED01"));
        (await newGuest.PostAsJsonAsync("/api/v1/orders", OrderBody(tableId, productId)))
            .StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task SessionToken_IsRejectedByStaffEndpoints()
    {
        var (tableId, productId) = await GetSeededTableAsync(SeededQrCode);
        var guest = ClientWithToken(await OpenSessionAsync(SeededQrCode));
        var orderId = await PlaceOrderAsync(guest, tableId, productId);
        var restaurantId = await AsOwnerAsync(db => db.Tables.IgnoreQueryFilters().Where(t => t.Id == tableId)
            .Select(t => t.RestaurantId).FirstAsync());

        // Plain [Authorize]: the default policy excludes table sessions.
        (await guest.GetAsync($"/api/v1/payments/{orderId}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Role-restricted endpoints: a table session has no role.
        (await guest.GetAsync($"/api/v1/orders?restaurantId={restaurantId}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await guest.PostAsJsonAsync($"/api/v1/orders/{orderId}/cancel", new { reason = "test" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task OrderCreation_IsRateLimitedPerTable_AndRenewingTheSessionDoesNotResetIt()
    {
        var qrCode = await AsOwnerAsync(db => db.Tables.IgnoreQueryFilters().OrderBy(t => t.Name)
            .Where(t => t.QrCode != SeededQrCode).Select(t => t.QrCode).FirstAsync());
        var (tableId, productId) = await GetSeededTableAsync(qrCode);

        for (var i = 0; i < RlsApiFactory.TableOrderPermitLimit; i++)
        {
            var session = ClientWithToken(await OpenSessionAsync(qrCode));
            (await session.PostAsJsonAsync("/api/v1/orders", OrderBody(tableId, productId)))
                .StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var renewed = ClientWithToken(await OpenSessionAsync(qrCode));
        var response = await renewed.PostAsJsonAsync("/api/v1/orders", OrderBody(tableId, productId));

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("code").GetString().Should().Be(AuthErrorCodes.RateLimited);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<string> OpenSessionAsync(string qrCode)
    {
        var response = await Factory.CreateClient().GetAsync($"/api/v1/qr/{qrCode}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"QR code {qrCode} should open a session");
        return (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("sessionToken").GetString()!;
    }

    private Task<(Guid TableId, Guid ProductId)> GetSeededTableAsync(string qrCode) =>
        AsOwnerAsync(async db =>
        {
            var table = await db.Tables.IgnoreQueryFilters().FirstAsync(t => t.QrCode == qrCode);
            var product = await db.Products.IgnoreQueryFilters().FirstAsync(p => p.RestaurantId == table.RestaurantId && p.IsAvailable && p.OptionGroups.Count == 0);
            return (table.Id, product.Id);
        });

    private static async Task<Guid> PlaceOrderAsync(HttpClient guest, Guid tableId, Guid productId)
    {
        var response = await guest.PostAsJsonAsync("/api/v1/orders", OrderBody(tableId, productId));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("orderId").GetGuid();
    }

    private static object OrderBody(Guid tableId, Guid productId) => new
    {
        tableId,
        customerId = (Guid?)null,
        items = new[] { new { productId, quantity = 1, notes = (string?)null } },
        notes = (string?)null,
        source = "QR"
    };

    private Task<string> CreateTenantWithTableAsync() =>
        AsOwnerAsync(async db =>
        {
            var plan = await db.Plans.FirstAsync();
            var tenant = Tenant.Create("Otro Restaurante", $"otro-{Guid.NewGuid():N}", plan.Id);
            await db.Tenants.AddAsync(tenant);

            var restaurant = Restaurant.Create(tenant.Id, "Otro Restaurante", "Calle Falsa 1", "+34 600 000 000", "otro@example.com");
            await db.Restaurants.AddAsync(restaurant);

            var table = Table.Create(tenant.Id, restaurant.Id, "Mesa 1", capacity: 2);
            await db.Tables.AddAsync(table);

            await db.SaveChangesAsync();
            return table.QrCode;
        });

    private string SignExpiredSessionToken(Table table)
    {
        var keys = Factory.Services.GetRequiredService<IRsaKeyProvider>();
        var settings = Factory.Services.GetRequiredService<IOptions<JwtSettings>>().Value;
        var issuedAt = DateTime.UtcNow.AddHours(-2);

        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim("tid", table.TenantId.ToString()),
                new Claim(QrSessionClaims.TokenUse, QrSessionClaims.TokenUseValue),
                new Claim(QrSessionClaims.RestaurantId, table.RestaurantId.ToString()),
                new Claim(QrSessionClaims.TableId, table.Id.ToString()),
                new Claim(QrSessionClaims.QrFingerprint, QrSessionClaims.Fingerprint(table.QrCode))
            ],
            notBefore: issuedAt,
            expires: issuedAt.AddMinutes(30),
            signingCredentials: new SigningCredentials(
                new RsaSecurityKey(keys.GetPrivateKey()), SecurityAlgorithms.RsaSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task ShouldBeUnauthorizedWithAsync(HttpResponseMessage response, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, body);
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString().Should().Be(code);
    }
}
