using System.Net;
using System.Net.Http.Json;
using RushOrder.API.IntegrationTests.Infrastructure;

namespace RushOrder.API.IntegrationTests.Authentication;

/// <summary>
/// Sign-up creates a tenant that stays, so one address gets five attempts an hour. Its own
/// factory keeps the other rate limit tests from spending the global allowance first.
/// </summary>
public sealed class OnboardingRateLimitTests : IClassFixture<RateLimitApiFactory>
{
    private readonly RateLimitApiFactory _factory;

    public OnboardingRateLimitTests(RateLimitApiFactory factory) => _factory = factory;

    [Fact]
    public async Task SignUp_IsRefusedAfterFiveAttemptsFromOneAddress()
    {
        var client = _factory.CreateClient();

        // Invalid requests still count: the limiter runs before the request is read.
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
            statuses.Add((await client.PostAsJsonAsync("/api/v1/onboarding/register", new { })).StatusCode);

        statuses.Take(5).Should().AllSatisfy(s => s.Should().Be(HttpStatusCode.BadRequest));
        statuses[5].Should().Be(HttpStatusCode.TooManyRequests);
    }
}
