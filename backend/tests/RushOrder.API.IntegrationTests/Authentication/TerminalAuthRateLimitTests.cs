using System.Net;
using System.Net.Http.Json;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Terminals;

namespace RushOrder.API.IntegrationTests.Authentication;

/// <summary>
/// PIN sign-in is limited per address by its own policy, whatever terminal or user it names.
/// The per user and terminal lockout is covered in PinLoginTests.
/// </summary>
public sealed class TerminalAuthRateLimitTests : IClassFixture<RateLimitApiFactory>
{
    private readonly RateLimitApiFactory _factory;

    public TerminalAuthRateLimitTests(RateLimitApiFactory factory) => _factory = factory;

    [Fact]
    public async Task PinSignIns_AreRefusedAfterThirtyAMinuteFromOneAddress()
    {
        var client = _factory.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 31; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/pin-login")
            {
                Content = JsonContent.Create(new { userId = Guid.NewGuid(), pin = "1234" })
            };
            request.Headers.Add(TerminalToken.HeaderName, $"terminal-{i}");
            statuses.Add((await client.SendAsync(request)).StatusCode);
        }

        statuses.Take(30).Should().NotContain(HttpStatusCode.TooManyRequests);
        statuses[30].Should().Be(HttpStatusCode.TooManyRequests);
    }
}
