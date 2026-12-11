using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.Application.Common.Interfaces;
using System.Net.Http.Json;
using RushOrder.API.IntegrationTests.Infrastructure;

namespace RushOrder.API.IntegrationTests.Authentication;

/// <summary>
/// Uses a dedicated factory that enables the global rate limiter (anonymous traffic: 100 req/min per IP).
/// Isolated from the shared "Integration" collection to avoid cross-test interference.
/// xUnit calls RateLimitApiFactory.InitializeAsync/DisposeAsync automatically via IAsyncLifetime.
/// </summary>
public sealed class RateLimitTests : IClassFixture<RateLimitApiFactory>
{
    private readonly RateLimitApiFactory _factory;

    public RateLimitTests(RateLimitApiFactory factory) => _factory = factory;

    [Fact]
    public async Task RateLimiter_Returns429_WhenBurstLimitExceeded()
    {
        var client = _factory.CreateClient();

        // Fire 101 concurrent requests — the FixedWindowLimiter (100 req/min, QueueLimit=0)
        // must reject at least one with 429.
        var tasks = Enumerable.Range(0, 101)
            .Select(_ => client.PostAsJsonAsync("/api/v1/auth/login", new
            {
                email    = TestConstants.OwnerEmail,
                password = "AnyPasswordTriggerRateLimit1!"
            }))
            .ToList();

        var responses = await Task.WhenAll(tasks);

        responses.Should().Contain(r => r.StatusCode == HttpStatusCode.TooManyRequests,
            "101 concurrent requests to the same IP partition must trigger the 100 req/min limiter");
    }

    [Fact]
    public async Task SignedInStaffAndHealthProbes_AreNotHeldBackByAnonymousTrafficFromTheSameAddress()
    {
        var anonymous = _factory.CreateClient();
        await Task.WhenAll(Enumerable.Range(0, 101).Select(_ => anonymous.GetAsync("/api/v1/qr/NOSUCHTABLE")));
        (await anonymous.GetAsync("/api/v1/qr/NOSUCHTABLE")).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);

        (await anonymous.GetAsync("/health/ready")).StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = _factory.Services.CreateScope();
        var db = _factory.CreateOwnerDbContext(scope);
        var owner = await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Email.Value == TestConstants.OwnerEmail);
        var staff = _factory.CreateClient();
        staff.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer", _factory.Services.GetRequiredService<IJwtTokenService>().GenerateAccessToken(owner, owner.TenantId).Token);
        (await staff.GetAsync("/api/v1/restaurants")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
