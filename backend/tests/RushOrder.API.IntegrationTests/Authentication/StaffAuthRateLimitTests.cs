using System.Net;
using System.Net.Http.Json;
using RushOrder.API.IntegrationTests.Infrastructure;

namespace RushOrder.API.IntegrationTests.Authentication;

/// <summary>
/// Password sign-in and its MFA step share ten attempts a minute per address, as customers get.
/// Its own factory keeps the other rate limit tests from spending the global allowance first.
/// </summary>
public sealed class StaffAuthRateLimitTests : IClassFixture<RateLimitApiFactory>
{
    private readonly RateLimitApiFactory _factory;

    public StaffAuthRateLimitTests(RateLimitApiFactory factory) => _factory = factory;

    [Fact]
    public async Task PasswordGuesses_AreRefusedAfterTenAMinuteFromOneAddress()
    {
        var client = _factory.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 8; i++)
            statuses.Add((await client.PostAsJsonAsync("/api/v1/auth/login",
                new { email = TestConstants.OwnerEmail, password = $"wrong-{i}" })).StatusCode);
        for (var i = 0; i < 3; i++)
            statuses.Add((await client.PostAsJsonAsync("/api/v1/auth/mfa/verify",
                new { tempToken = "not-a-token", code = "000000" })).StatusCode);

        statuses.Take(10).Should().NotContain(HttpStatusCode.TooManyRequests);
        statuses[10].Should().Be(HttpStatusCode.TooManyRequests);
    }
}
