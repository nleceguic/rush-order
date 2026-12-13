using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using RushOrder.Application.Common.Security;

namespace RushOrder.API.RateLimiting;

/// <summary>Who a request is counted against by the global limiter, and how many it may make a minute.</summary>
public static class GlobalRateLimit
{
    public const int AnonymousPermitsPerMinute = 100;
    public const int SignedInPermitsPerMinute = 300;

    // The public demo is open to anyone: a busy restaurant's terminal stays well under this, a
    // script hammering the demo does not.
    public const int DemoSignedInPermitsPerMinute = 60;

    /// <param name="demoTenantId">The public demo's tenant, whose callers get the tighter limit.</param>
    public static (string Key, int Permits) PartitionFor(HttpContext ctx, Guid? demoTenantId = null)
    {
        var user = ctx.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            var permits = IsDemo(user, demoTenantId) ? DemoSignedInPermitsPerMinute : SignedInPermitsPerMinute;

            if (user.FindFirstValue(QrSessionClaims.TokenUse) == QrSessionClaims.TokenUseValue
                && user.FindFirstValue(QrSessionClaims.TableId) is { } tableId)
                return ($"table:{tableId}", permits);

            var subject = user.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (subject is not null) return ($"user:{subject}", permits);
        }

        return ($"ip:{ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown"}", AnonymousPermitsPerMinute);
    }

    public static bool IsDemo(ClaimsPrincipal user, Guid? demoTenantId) =>
        demoTenantId is { } demo && Guid.TryParse(user.FindFirstValue("tid"), out var tenant) && tenant == demo;
}
