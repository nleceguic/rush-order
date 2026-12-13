using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using RushOrder.API.RateLimiting;
using RushOrder.Infrastructure.Services;
using RushOrder.Infrastructure.Settings;

namespace RushOrder.API.IntegrationTests.Demo;

/// <summary>The rules of demo mode that need no database.</summary>
public sealed class DemoScheduleTests
{
    private static readonly TimeZoneInfo Madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
    private static readonly TimeOnly FourAm = new(4, 0);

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

        GlobalRateLimit.PartitionFor(Signed(demo), demo).Permits.Should().Be(GlobalRateLimit.DemoSignedInPermitsPerMinute);
        GlobalRateLimit.PartitionFor(Signed(Guid.NewGuid()), demo).Permits.Should().Be(GlobalRateLimit.SignedInPermitsPerMinute);
        GlobalRateLimit.PartitionFor(Signed(demo), null).Permits.Should().Be(GlobalRateLimit.SignedInPermitsPerMinute);
    }

    private static HttpContext Signed(Guid tenantId) => new DefaultHttpContext
    {
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString()), new Claim("tid", tenantId.ToString())], "test")),
    };
}
