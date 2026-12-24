using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Auth.Commands;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence.Seeders;

namespace RushOrder.API.IntegrationTests.Terminals;

/// <summary>
/// Pairing terminals and signing staff in by PIN, with Row-Level Security enforced: the terminal
/// token is the only thing the device sends, so the tenant has to come from it.
/// </summary>
public sealed class PinLoginTests : RlsIntegrationTestBase
{
    public PinLoginTests(RlsApiFactory factory) : base(factory) { }

    [Fact]
    public async Task DemoTerminal_ListsTheSeededStaff_AndPin1234SignsThemIn()
    {
        var staff = await ListStaffAsync(DatabaseSeeder.DemoTerminalToken);

        staff.Select(s => s.GetProperty("displayName").GetString())
            .Should().BeEquivalentTo(["Carlos", "Sofía", "Miguel", "Lucía"]);
        var waiter = staff.Single(s => s.GetProperty("role").GetString() == nameof(UserRole.Waiter));
        waiter.GetProperty("initials").GetString().Should().Be("ML");

        var login = await PinLoginAsync(DatabaseSeeder.DemoTerminalToken, waiter.GetProperty("userId").GetGuid(), "1234");

        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = await DataAsync(login);
        data.GetProperty("refreshToken").GetString().Should().NotBeNullOrEmpty();
        data.GetProperty("user").GetProperty("role").GetString().Should().Be(nameof(UserRole.Waiter));

        // The access token is a normal staff token.
        var restaurantId = await DemoRestaurantIdAsync();
        var asWaiter = ClientWithToken(data.GetProperty("accessToken").GetString()!);
        (await asWaiter.GetAsync($"/api/v1/service-requests?restaurantId={restaurantId}"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Pairing_StoresOnlyTheTokenHash_AndRevokingStopsTheToken()
    {
        var owner = ClientWithToken(await StaffTokenAsync("owner@demo.com"));
        var restaurantId = await DemoRestaurantIdAsync();

        var paired = await owner.PostAsJsonAsync("/api/v1/terminals", new { restaurantId, name = "Cocina" });
        paired.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await DataAsync(paired);
        var token = body.GetProperty("token").GetString()!;
        var terminalId = body.GetProperty("terminal").GetProperty("id").GetGuid();
        token.Length.Should().BeGreaterThanOrEqualTo(64);

        var stored = await AsOwnerAsync(db => db.Terminals.IgnoreQueryFilters().SingleAsync(t => t.Id == terminalId));
        stored.TokenHash.Should().Be(Terminal.HashToken(token)).And.NotBe(token);

        var listed = await DataAsync(await owner.GetAsync($"/api/v1/terminals?restaurantId={restaurantId}"));
        listed.EnumerateArray().Select(t => t.GetProperty("name").GetString()).Should().Contain(["Sala 1", "Cocina"]);
        (await ListStaffAsync(token)).Should().HaveCount(4);

        (await owner.PostAsync($"/api/v1/terminals/{terminalId}/revoke", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await StaffRequestAsync(token)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var waiterId = await UserIdAsync("waiter@demo.com");
        (await PinLoginAsync(token, waiterId, "1234")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("waiter@demo.com")]
    [InlineData("kitchen@demo.com")]
    public async Task OnlyOwnersAndManagersCanPairTerminals(string email)
    {
        var staff = ClientWithToken(await StaffTokenAsync(email));

        var response = await staff.PostAsJsonAsync("/api/v1/terminals",
            new { restaurantId = await DemoRestaurantIdAsync(), name = "Barra" });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task WrongPin_FailsAndFiveFailuresLockThatUserOutOnThatTerminal()
    {
        var token = await PairAsync("Terraza");
        var waiterId = await UserIdAsync("waiter@demo.com");

        for (var attempt = 1; attempt < 5; attempt++)
            (await ErrorAsync(await PinLoginAsync(token, waiterId, "9999"))).Should().Be(PinLoginCommandHandler.InvalidPinMessage);

        (await ErrorAsync(await PinLoginAsync(token, waiterId, "9999"))).Should().Be(PinLoginCommandHandler.LockedOutMessage);
        var rightPinWhileLocked = await PinLoginAsync(token, waiterId, "1234");
        rightPinWhileLocked.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ErrorAsync(rightPinWhileLocked)).Should().Be(PinLoginCommandHandler.LockedOutMessage);
        (await CodeAsync(await PinLoginAsync(token, waiterId, "1234"))).Should().Be(PinLoginCommandHandler.LockedOutCode);

        // The lockout is per user and terminal.
        (await PinLoginAsync(token, await UserIdAsync("kitchen@demo.com"), "1234")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PinLoginAsync(DatabaseSeeder.DemoTerminalToken, waiterId, "1234")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // The global rate limit counts a PIN session per user and terminal, so the terminal has to
    // survive every refresh of the session.
    [Fact]
    public async Task PinSignIn_NamesTheTerminalInTheToken_AndRefreshKeepsIt()
    {
        var token = await PairAsync("Barra");
        var terminalId = await AsOwnerAsync(db => db.Terminals.IgnoreQueryFilters()
            .Where(t => t.TokenHash == Terminal.HashToken(token)).Select(t => t.Id).SingleAsync());

        var login = await DataAsync(await PinLoginAsync(token, await UserIdAsync("waiter@demo.com"), "1234"));
        TerminalClaim(login.GetProperty("accessToken").GetString()!).Should().Be(terminalId.ToString());

        var refreshed = await Factory.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh",
            new { refreshToken = login.GetProperty("refreshToken").GetString() });
        refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        TerminalClaim((await DataAsync(refreshed)).GetProperty("accessToken").GetString()!).Should().Be(terminalId.ToString());

        TerminalClaim(await StaffTokenAsync("waiter@demo.com")).Should().BeNull();
    }

    [Fact]
    public async Task UnknownUser_GetsTheSameAnswerAsAWrongPin()
    {
        var unknown = await PinLoginAsync(DatabaseSeeder.DemoTerminalToken, Guid.NewGuid(), "1234");
        var wrongPin = await PinLoginAsync(DatabaseSeeder.DemoTerminalToken, await UserIdAsync("manager@demo.com"), "4321");

        unknown.StatusCode.Should().Be(wrongPin.StatusCode).And.Be(HttpStatusCode.UnprocessableEntity);
        (await ErrorAsync(unknown)).Should().Be(await ErrorAsync(wrongPin));
    }

    [Fact]
    public async Task TerminalOfAnotherTenant_SeesOnlyItsOwnStaff_AndCannotSignInOurs()
    {
        var otherToken = await CreateOtherTenantTerminalAsync();

        var staff = await ListStaffAsync(otherToken);
        staff.Select(s => s.GetProperty("displayName").GetString()).Should().Equal("Otra");

        var ours = await PinLoginAsync(otherToken, await UserIdAsync("waiter@demo.com"), "1234");
        ours.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ErrorAsync(ours)).Should().Be(PinLoginCommandHandler.InvalidPinMessage);
    }

    [Fact]
    public async Task TerminalInfo_DescribesTheTokensTerminal_AndRejectsUnknownTokens()
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Add(TerminalToken.HeaderName, DatabaseSeeder.DemoTerminalToken);

        var response = await client.GetAsync("/api/v1/auth/terminal");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var info = await DataAsync(response);
        info.GetProperty("terminalName").GetString().Should().Be(DatabaseSeeder.DemoTerminalName);
        info.GetProperty("restaurantName").GetString().Should().Be("El Rincón del Chef");
        info.GetProperty("restaurantId").GetGuid().Should().Be(await DemoRestaurantIdAsync());

        var unknown = Factory.CreateClient();
        unknown.DefaultRequestHeaders.Add(TerminalToken.HeaderName, "not-a-terminal");
        (await unknown.GetAsync("/api/v1/auth/terminal")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Factory.CreateClient().GetAsync("/api/v1/auth/terminal")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TerminalToken_IsNotABearerToken_AndUnknownTokensAreRejected()
    {
        var asBearer = ClientWithToken(DatabaseSeeder.DemoTerminalToken);
        (await asBearer.GetAsync($"/api/v1/service-requests?restaurantId={await DemoRestaurantIdAsync()}"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await StaffRequestAsync("not-a-terminal")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Factory.CreateClient().GetAsync("/api/v1/auth/terminal/staff")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task StaffChangeTheirOwnPin_AndOnlyOwnersResetAnOwnersPin()
    {
        var waiterId = await UserIdAsync("waiter@demo.com");
        var waiter = ClientWithToken(await StaffTokenAsync("waiter@demo.com"));
        (await waiter.PutAsJsonAsync("/api/v1/auth/pin", new { pin = "2468" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await PinLoginAsync(DatabaseSeeder.DemoTerminalToken, waiterId, "2468")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await waiter.PutAsJsonAsync("/api/v1/auth/pin", new { pin = "12a4" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var manager = ClientWithToken(await StaffTokenAsync("manager@demo.com"));
        var ownerId = await UserIdAsync("owner@demo.com");
        (await manager.PutAsJsonAsync($"/api/v1/auth/users/{ownerId}/pin", new { pin = "0000" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await manager.PutAsJsonAsync($"/api/v1/auth/users/{waiterId}/pin", new { pin = "5555" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await PinLoginAsync(DatabaseSeeder.DemoTerminalToken, waiterId, "5555")).StatusCode.Should().Be(HttpStatusCode.OK);

        var owner = ClientWithToken(await StaffTokenAsync("owner@demo.com"));
        (await owner.PutAsJsonAsync($"/api/v1/auth/users/{ownerId}/pin", new { pin = "7777" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // ── helpers ────────────────────────────────────────────────────────────────

    private static string? TerminalClaim(string accessToken) =>
        new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(accessToken)
            .Claims.SingleOrDefault(c => c.Type == RushOrder.Application.Common.Security.StaffClaims.TerminalId)?.Value;

    private Task<HttpResponseMessage> StaffRequestAsync(string terminalToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/terminal/staff");
        request.Headers.Add(TerminalToken.HeaderName, terminalToken);
        return Factory.CreateClient().SendAsync(request);
    }

    private async Task<IReadOnlyList<JsonElement>> ListStaffAsync(string terminalToken)
    {
        var response = await StaffRequestAsync(terminalToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await DataAsync(response)).EnumerateArray().ToList();
    }

    private Task<HttpResponseMessage> PinLoginAsync(string terminalToken, Guid userId, string pin)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/pin-login")
        {
            Content = JsonContent.Create(new { userId, pin })
        };
        request.Headers.Add(TerminalToken.HeaderName, terminalToken);
        return Factory.CreateClient().SendAsync(request);
    }

    private async Task<string> PairAsync(string name)
    {
        var owner = ClientWithToken(await StaffTokenAsync("owner@demo.com"));
        var response = await owner.PostAsJsonAsync("/api/v1/terminals",
            new { restaurantId = await DemoRestaurantIdAsync(), name });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await DataAsync(response)).GetProperty("token").GetString()!;
    }

    private Task<string> CreateOtherTenantTerminalAsync() =>
        AsOwnerAsync(async db =>
        {
            var plan = await db.Plans.FirstAsync();
            var tenant = Tenant.Create("Otro Restaurante", $"otro-{Guid.NewGuid():N}", plan.Id);
            await db.Tenants.AddAsync(tenant);

            var restaurant = Restaurant.Create(tenant.Id, "Otro Restaurante", "Calle Falsa 1", "+34 600 000 000", "otro@example.com");
            await db.Restaurants.AddAsync(restaurant);

            var hasher = Factory.Services.GetRequiredService<IPasswordHasher>();
            var user = User.Create(tenant.Id, $"otra-{Guid.NewGuid():N}@example.com", hasher.Hash("Otra1234!"), "Otra", "Persona", UserRole.Waiter);
            user.AddRestaurant(restaurant.Id);
            user.SetPinHash(hasher.Hash("1234"));
            await db.Users.AddAsync(user);

            var rawToken = TerminalToken.Generate();
            await db.Terminals.AddAsync(Terminal.Pair(tenant.Id, restaurant.Id, "Sala", Terminal.HashToken(rawToken), user.Id));

            await db.SaveChangesAsync();
            return rawToken;
        });

    private async Task<string> StaffTokenAsync(string email)
    {
        // Email login does not run under Row-Level Security yet, so mint the token it would issue.
        var user = await AsOwnerAsync(db => db.Users.IgnoreQueryFilters().SingleAsync(u => u.Email.Value == email));
        var jwt = Factory.Services.GetRequiredService<IJwtTokenService>();
        return jwt.GenerateAccessToken(user, user.TenantId).Token;
    }

    private Task<Guid> UserIdAsync(string email) =>
        AsOwnerAsync(db => db.Users.IgnoreQueryFilters().Where(u => u.Email.Value == email).Select(u => u.Id).SingleAsync());

    private Task<Guid> DemoRestaurantIdAsync() =>
        AsOwnerAsync(db => db.Terminals.IgnoreQueryFilters()
            .Where(t => t.TokenHash == Terminal.HashToken(DatabaseSeeder.DemoTerminalToken))
            .Select(t => t.RestaurantId)
            .SingleAsync());

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private static async Task<string?> ErrorAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
}
