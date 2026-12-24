using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using RushOrder.Application.Common.Security;

namespace RushOrder.API.RateLimiting;

/// <summary>Who a request is counted against by the global limiter, and how many it may make a minute.</summary>
public static class GlobalRateLimit
{
    public const int AnonymousPermitsPerMinute = 100;
    public const int SignedInPermitsPerMinute = 300;

    // The public demo is open to anyone: a guest's phone stays well under this, a script hammering
    // a table does not.
    public const int DemoTablePermitsPerMinute = 60;

    // A terminal switching screens quickly passes sixty calls a minute. Every visitor signs
    // in as the same seeded staff, so the demo counts them per address as well as per user.
    public const int DemoStaffPermitsPerMinute = 120;

    /// <param name="demoTenantId">The public demo's tenant, whose callers get the tighter limits.</param>
    public static (string Key, int Permits) PartitionFor(HttpContext ctx, Guid? demoTenantId = null)
    {
        var user = ctx.User;
        var address = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (user.Identity?.IsAuthenticated == true)
        {
            var demo = IsDemo(user, demoTenantId);

            if (user.FindFirstValue(QrSessionClaims.TokenUse) == QrSessionClaims.TokenUseValue
                && user.FindFirstValue(QrSessionClaims.TableId) is { } tableId)
                return ($"table:{tableId}", demo ? DemoTablePermitsPerMinute : SignedInPermitsPerMinute);

            var subject = user.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (subject is not null)
            {
                // One person may hold a shift on several terminals at once, and each needs its
                // own allowance. The terminal comes from the signed token, so a caller cannot
                // invent new ones; a password sign-in has none and is counted per user.
                var key = user.FindFirstValue(StaffClaims.TerminalId) is { } terminal
                    ? $"user:{subject}:terminal:{terminal}"
                    : $"user:{subject}";
                return demo
                    ? ($"{key}:ip:{address}", DemoStaffPermitsPerMinute)
                    : (key, SignedInPermitsPerMinute);
            }
        }

        return ($"ip:{address}", AnonymousPermitsPerMinute);
    }

    public static bool IsDemo(ClaimsPrincipal user, Guid? demoTenantId) =>
        demoTenantId is { } demo && Guid.TryParse(user.FindFirstValue("tid"), out var tenant) && tenant == demo;
}
