using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using RushOrder.API.RateLimiting;
using RushOrder.Application.Common.Security;

namespace RushOrder.API.IntegrationTests.RateLimiting;

public sealed class GlobalRateLimitTests
{
    // A person who opens a shift on two terminals must not let a busy one throttle the other.
    [Fact]
    public void OneUserOnTwoTerminals_GetsAnAllowancePerTerminal()
    {
        var user = Guid.NewGuid();
        var bar = Guid.NewGuid();

        var onBar = GlobalRateLimit.PartitionFor(Staff(user, bar));
        var onKitchen = GlobalRateLimit.PartitionFor(Staff(user, Guid.NewGuid()));

        onBar.Key.Should().NotBe(onKitchen.Key);
        onBar.Permits.Should().Be(GlobalRateLimit.SignedInPermitsPerMinute);
        GlobalRateLimit.PartitionFor(Staff(user, bar, "203.0.113.9")).Key.Should().Be(onBar.Key);
    }

    [Fact]
    public void APasswordSignIn_IsCountedPerUser()
    {
        var user = Guid.NewGuid();

        GlobalRateLimit.PartitionFor(Staff(user, null, "203.0.113.1")).Key
            .Should().Be(GlobalRateLimit.PartitionFor(Staff(user, null, "203.0.113.2")).Key)
            .And.NotBe(GlobalRateLimit.PartitionFor(Staff(user, Guid.NewGuid())).Key);
    }

    [Fact]
    public void DemoStaff_StayCountedPerAddress_OnEachTerminal()
    {
        var demo = Guid.NewGuid();
        var user = Guid.NewGuid();
        var terminal = Guid.NewGuid();

        GlobalRateLimit.PartitionFor(Staff(user, terminal, "203.0.113.1", demo), demo).Key
            .Should().NotBe(GlobalRateLimit.PartitionFor(Staff(user, terminal, "203.0.113.2", demo), demo).Key);
    }

    private static HttpContext Staff(Guid userId, Guid? terminalId, string? address = null, Guid? tenantId = null)
    {
        var claims = new List<Claim>
        {
            new("sub", userId.ToString()),
            new("tid", (tenantId ?? Guid.NewGuid()).ToString()),
        };
        if (terminalId is { } terminal)
            claims.Add(new Claim(StaffClaims.TerminalId, terminal.ToString()));

        var ctx = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
        if (address is not null) ctx.Connection.RemoteIpAddress = IPAddress.Parse(address);
        return ctx;
    }
}
