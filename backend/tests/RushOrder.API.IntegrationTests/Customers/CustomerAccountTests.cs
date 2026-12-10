using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.Customers;

public sealed class CustomerAccountTests : IntegrationTestBase
{
    private const string Password = "Cliente1234";

    public CustomerAccountTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task Register_ThenMe_ReturnsTheNewAccount()
    {
        var (restaurantId, _, _) = await GetSeededIdsAsync();

        var session = await RegisterAsync(restaurantId, "ana@example.com");

        var client = ClientWith(session.AccessToken);
        var me = await client.GetAsync("/api/v1/auth/customer/me");

        me.StatusCode.Should().Be(HttpStatusCode.OK);
        var user = (await me.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        user.GetProperty("email").GetString().Should().Be("ana@example.com");
        user.GetProperty("fullName").GetString().Should().Be("Ana López");
        user.GetProperty("loyaltyPoints").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task CustomerToken_IsRejectedByStaffEndpoints()
    {
        var (restaurantId, _, _) = await GetSeededIdsAsync();
        var session = await RegisterAsync(restaurantId, "ana@example.com");
        var client = ClientWith(session.AccessToken);

        // One endpoint restricted by role, one that only asks for any authenticated user.
        var byRole = await client.GetAsync($"/api/v1/tables?restaurantId={restaurantId}");
        var anyUser = await client.PostAsync("/api/v1/auth/mfa/setup", null);

        byRole.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        anyUser.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task StaffToken_IsRejectedByCustomerEndpoints()
    {
        var owner = await Auth.GetOwnerClientAsync();

        var me = await owner.GetAsync("/api/v1/auth/customer/me");

        me.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Register_WithAnEmailAlreadyInUse_Returns422()
    {
        var (restaurantId, _, _) = await GetSeededIdsAsync();
        await RegisterAsync(restaurantId, "ana@example.com");

        var again = await Factory.CreateClient().PostAsJsonAsync("/api/v1/auth/customer/register", new
        {
            restaurantId, fullName = "Otra Ana", email = "ANA@example.com", password = Password,
            deviceFingerprint = "device-2",
        });

        again.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Fails_AndWithTheRightOne_Succeeds()
    {
        var (restaurantId, _, _) = await GetSeededIdsAsync();
        await RegisterAsync(restaurantId, "ana@example.com");
        var client = Factory.CreateClient();

        var wrong = await client.PostAsJsonAsync("/api/v1/auth/customer/login",
            new { restaurantId, email = "ana@example.com", password = "incorrecta" });
        var right = await client.PostAsJsonAsync("/api/v1/auth/customer/login",
            new { restaurantId, email = "ana@example.com", password = Password });

        wrong.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        right.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CustomerRefreshToken_RotatesOnTheCustomerEndpoint_AndIsRefusedByTheStaffOne()
    {
        var (restaurantId, _, _) = await GetSeededIdsAsync();
        var session = await RegisterAsync(restaurantId, "ana@example.com");
        var client = Factory.CreateClient();

        var staff = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        var customer = await client.PostAsJsonAsync("/api/v1/auth/customer/refresh", new { refreshToken = session.RefreshToken });

        staff.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        customer.StatusCode.Should().Be(HttpStatusCode.OK);
        var rotated = (await customer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        rotated.GetProperty("refreshToken").GetString().Should().NotBe(session.RefreshToken);
    }

    [Fact]
    public async Task Order_WithPoints_ChargesTheDiscountedTotal_AndCancellingReturnsThePoints()
    {
        var (restaurantId, tableId, productId) = await GetSeededIdsAsync();
        var session = await RegisterAsync(restaurantId, "ana@example.com");
        await GrantPointsAsync(session.CustomerId, 1000);

        var guest = await GuestAtTableAsync(tableId, session.AccessToken);
        var response = await guest.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            items = new[] { new { productId, quantity = 4 } },
            source = "QR",
            redeemedPoints = 50,
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var orderId = Guid.Parse((await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("orderId").GetString()!);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var order = await db.Orders.IgnoreQueryFilters().FirstAsync(o => o.Id == orderId);
            var customer = await db.Customers.IgnoreQueryFilters().FirstAsync(c => c.Id == session.CustomerId);

            order.CustomerId.Should().Be(session.CustomerId);
            order.RedeemedPoints.Should().Be(50);
            order.DiscountAmount.Amount.Should().Be(0.50m);
            order.Total.Amount.Should().Be(order.Subtotal.Amount - 0.50m);
            customer.LoyaltyPoints.Should().Be(950);
        }

        var owner = await Auth.GetOwnerClientAsync();
        var cancel = await owner.PatchAsJsonAsync($"/api/v1/orders/{orderId}/status",
            new { status = OrderStatus.Cancelled.ToString(), note = "Pedido duplicado" });
        cancel.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var customer = await db.Customers.IgnoreQueryFilters().FirstAsync(c => c.Id == session.CustomerId);
            customer.LoyaltyPoints.Should().Be(1000);
        }
    }

    [Fact]
    public async Task Order_WithPoints_WithoutACustomerToken_Returns422()
    {
        var (_, tableId, productId) = await GetSeededIdsAsync();

        var guest = await GuestAtTableAsync(tableId);
        var response = await guest.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            items = new[] { new { productId, quantity = 1 } },
            source = "QR",
            redeemedPoints = 10,
        });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Order_RedeemingMoreThanThePolicyAllows_Returns422_AndKeepsTheBalance()
    {
        var (restaurantId, tableId, productId) = await GetSeededIdsAsync();
        var session = await RegisterAsync(restaurantId, "ana@example.com");
        await GrantPointsAsync(session.CustomerId, 100_000);

        // One unit can never be covered in full: points pay at most 20 % of the order.
        var guest = await GuestAtTableAsync(tableId, session.AccessToken);
        var response = await guest.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId,
            items = new[] { new { productId, quantity = 1 } },
            source = "QR",
            redeemedPoints = 100_000,
        });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Customers.IgnoreQueryFilters().FirstAsync(c => c.Id == session.CustomerId))
            .LoyaltyPoints.Should().Be(100_000);
    }

    [Fact]
    public async Task OrderHistory_ListsOnlyTheCustomersOrders_WithTheOptionsToOrderThemAgain()
    {
        var (restaurantId, tableId, _) = await GetSeededIdsAsync();
        Guid croquetasId, fullPortion;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var croquetas = await db.Products.IgnoreQueryFilters().SingleAsync(p => p.Name == "Croquetas de jamón ibérico");
            croquetasId = croquetas.Id;
            fullPortion = croquetas.OptionGroups[0].Options[1].Id;
        }
        var ana = await RegisterAsync(restaurantId, "ana@example.com");
        var luis = await RegisterAsync(restaurantId, "luis@example.com");

        var asAna = await GuestAtTableAsync(tableId, ana.AccessToken);
        (await asAna.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId, source = "QR",
            items = new[] { new { productId = croquetasId, quantity = 2, notes = "Bien doradas", optionIds = new[] { fullPortion } } },
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        var asGuest = await GuestAtTableAsync(tableId);
        (await asGuest.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId, source = "QR",
            items = new[] { new { productId = croquetasId, quantity = 1, optionIds = new[] { fullPortion } } },
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        var anaHistory = await ClientWith(ana.AccessToken).GetFromJsonAsync<JsonElement>("/api/v1/profile/orders");
        var luisHistory = await ClientWith(luis.AccessToken).GetFromJsonAsync<JsonElement>("/api/v1/profile/orders");

        var order = anaHistory.GetProperty("data").EnumerateArray().Should().ContainSingle().Subject;
        order.GetProperty("restaurantName").GetString().Should().NotBeNullOrEmpty();
        order.GetProperty("total").GetDecimal().Should().Be(31.00m);
        order.GetProperty("status").GetString().Should().Be("Pending");
        var item = order.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("productId").GetGuid().Should().Be(croquetasId);
        item.GetProperty("quantity").GetInt32().Should().Be(2);
        item.GetProperty("notes").GetString().Should().Be("Bien doradas");
        item.GetProperty("modifiers").EnumerateArray().Select(m => m.GetString()).Should().Equal("Ración: Ración · 12 uds");
        item.GetProperty("optionIds").EnumerateArray().Select(m => m.GetGuid()).Should().Equal(fullPortion);
        luisHistory.GetProperty("data").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task OrderHistory_NeedsACustomerToken()
    {
        var anonymous = await Factory.CreateClient().GetAsync("/api/v1/profile/orders");
        var staff = await (await Auth.GetOwnerClientAsync()).GetAsync("/api/v1/profile/orders");

        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        staff.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);
    }

    private sealed record CustomerSession(Guid CustomerId, string AccessToken, string RefreshToken);

    private async Task<CustomerSession> RegisterAsync(Guid restaurantId, string email)
    {
        var response = await Factory.CreateClient().PostAsJsonAsync("/api/v1/auth/customer/register", new
        {
            restaurantId, fullName = "Ana López", email, password = Password, deviceFingerprint = "device-1",
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var data = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        return new CustomerSession(
            Guid.Parse(data.GetProperty("user").GetProperty("id").GetString()!),
            data.GetProperty("accessToken").GetString()!,
            data.GetProperty("refreshToken").GetString()!);
    }

    private HttpClient ClientWith(string accessToken)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private async Task GrantPointsAsync(Guid customerId, int points)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = await db.Customers.IgnoreQueryFilters().FirstAsync(c => c.Id == customerId);
        customer.AddLoyaltyPoints(points);
        await db.SaveChangesAsync();
    }

    // Orders come from a guest holding the table session; a signed-in customer adds their own token.
    private async Task<HttpClient> GuestAtTableAsync(Guid tableId, string? customerAccessToken = null)
    {
        string qrCode;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            qrCode = (await db.Tables.IgnoreQueryFilters().FirstAsync(t => t.Id == tableId)).QrCode;
        }

        var client = await Auth.GetTableSessionClientAsync(qrCode);
        if (customerAccessToken is not null)
            client.DefaultRequestHeaders.Add(RushOrder.Infrastructure.Identity.CustomerAuthentication.TokenHeader, customerAccessToken);
        return client;
    }

    private async Task<(Guid RestaurantId, Guid TableId, Guid ProductId)> GetSeededIdsAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var restaurant = await db.Restaurants.IgnoreQueryFilters().FirstAsync();
        var table = await db.Tables.IgnoreQueryFilters()
            .FirstAsync(t => t.RestaurantId == restaurant.Id && t.Status == TableStatus.Free);
        var product = await db.Products.IgnoreQueryFilters()
            .FirstAsync(p => p.RestaurantId == restaurant.Id && p.IsAvailable && p.OptionGroups.Count == 0);

        return (restaurant.Id, table.Id, product.Id);
    }
}
