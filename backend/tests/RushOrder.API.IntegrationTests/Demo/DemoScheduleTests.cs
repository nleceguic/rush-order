using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using RushOrder.API.RateLimiting;
using RushOrder.Application.Common.Security;
using RushOrder.Infrastructure.Services;
using RushOrder.Infrastructure.Settings;

namespace RushOrder.API.IntegrationTests.Demo;

/// <summary>The rules of demo mode that need no database.</summary>
public sealed class DemoScheduleTests
{
    private static readonly TimeZoneInfo Madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
    private static readonly TimeOnly FourAm = new(4, 0);

    [Theory]
    [InlineData("2026-12-14T11:10:00Z", "2026-12-14T11:30:00Z")]
    [InlineData("2026-12-14T11:30:00Z", "2026-12-14T12:30:00Z")]
    [InlineData("2026-12-14T23:45:00Z", "2026-12-15T00:30:00Z")]
    public void DemoActivity_RunsAtHalfPastEveryHour(string now, string next) =>
        DemoActivityService.NextRun(DateTimeOffset.Parse(now)).Should().Be(DateTimeOffset.Parse(next));

    [Theory]
    // Winter (UTC+1): 04:00 in Madrid is 03:00 UTC.
    [InlineData("2026-12-13T02:59:00Z", "2026-12-13T03:00:00Z", "2026-12-12T03:00:00Z")]
    [InlineData("2026-12-13T03:00:00Z", "2026-12-14T03:00:00Z", "2026-12-13T03:00:00Z")]
    // Summer (UTC+2): 02:00 UTC.
    [InlineData("2027-07-01T12:00:00Z", "2027-07-02T02:00:00Z", "2027-07-01T02:00:00Z")]
    // The night the clocks go forward (28 March 2027, 02:00 → 03:00): 04:00 still exists, at UTC+2.
    [InlineData("2027-03-27T23:30:00Z", "2027-03-28T02:00:00Z", "2027-03-27T03:00:00Z")]
    public void ResetTimes_FollowMadridTime(string now, string next, string previous)
    {
        var at = DateTimeOffset.Parse(now);

        DemoResetService.NextReset(at, FourAm, Madrid).Should().Be(DateTimeOffset.Parse(next));
        DemoResetService.PreviousReset(at, FourAm, Madrid).Should().Be(DateTimeOffset.Parse(previous));
    }

    [Fact]
    public void ATimeSkippedByDaylightSaving_MovesToTheHourAfter()
    {
        // 02:30 does not exist in Madrid on 28 March 2027.
        DemoResetService.NextReset(DateTimeOffset.Parse("2027-03-27T12:00:00Z"), new TimeOnly(2, 30), Madrid)
            .Should().Be(DateTimeOffset.Parse("2027-03-28T01:30:00Z"));
    }

    [Theory]
    [InlineData("sk_test_a", "pk_test_b", true)]
    [InlineData("rk_test_a", "pk_test_b", true)]
    [InlineData("sk_live_a", "pk_test_b", false)]
    [InlineData("sk_test_a", "pk_live_b", false)]
    public void OnlyTestKeysCountAsTestMode(string secret, string publishable, bool testMode) =>
        new StripeOptions { SecretKey = secret, PublishableKey = publishable }.UsesTestMode.Should().Be(testMode);

    [Theory]
    [InlineData(false, null, true)]
    [InlineData(true, null, false)]
    [InlineData(true, "short", false)]
    [InlineData(true, "0123456789abcdef0123456789abcdef", true)]
    public void DemoMode_NeedsALongTerminalToken(bool enabled, string? token, bool valid) =>
        new DemoOptions { Enabled = enabled, TerminalToken = token }.IsValid(out _).Should().Be(valid);

    [Fact]
    public void DemoTenantCallers_GetTheTighterLimit_OthersTheUsualOne()
    {
        var demo = Guid.NewGuid();

        GlobalRateLimit.PartitionFor(Signed(demo), demo).Permits.Should().Be(GlobalRateLimit.DemoStaffPermitsPerMinute);
        GlobalRateLimit.PartitionFor(Signed(Guid.NewGuid()), demo).Permits.Should().Be(GlobalRateLimit.SignedInPermitsPerMinute);
        GlobalRateLimit.PartitionFor(Signed(demo), null).Permits.Should().Be(GlobalRateLimit.SignedInPermitsPerMinute);
    }

    // Every visitor signs in to the demo as the same seeded staff, so counting by user alone would
    // let one of them throttle everybody else.
    [Fact]
    public void DemoStaff_AreCountedPerAddress_OthersPerUser()
    {
        var demo = Guid.NewGuid();
        var user = Guid.NewGuid();

        GlobalRateLimit.PartitionFor(Signed(demo, user, "203.0.113.1"), demo).Key
            .Should().NotBe(GlobalRateLimit.PartitionFor(Signed(demo, user, "203.0.113.2"), demo).Key);

        var tenant = Guid.NewGuid();
        GlobalRateLimit.PartitionFor(Signed(tenant, user, "203.0.113.1"), demo).Key
            .Should().Be(GlobalRateLimit.PartitionFor(Signed(tenant, user, "203.0.113.2"), demo).Key);
    }

    [Fact]
    public void ADemoTable_KeepsItsOwnLimit()
    {
        var demo = Guid.NewGuid();
        var table = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("tid", demo.ToString()),
                new Claim(QrSessionClaims.TokenUse, QrSessionClaims.TokenUseValue),
                new Claim(QrSessionClaims.TableId, Guid.NewGuid().ToString()),
            ], "test")),
        };

        GlobalRateLimit.PartitionFor(table, demo).Permits.Should().Be(GlobalRateLimit.DemoTablePermitsPerMinute);
    }

    private static HttpContext Signed(Guid tenantId, Guid? userId = null, string? address = null)
    {
        var ctx = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("sub", (userId ?? Guid.NewGuid()).ToString()), new Claim("tid", tenantId.ToString())], "test")),
        };
        if (address is not null) ctx.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(address);
        return ctx;
    }
}
