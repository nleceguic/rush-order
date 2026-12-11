using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using RushOrder.Application.Common.Security;

namespace RushOrder.API.RateLimiting;

/// <summary>Who a request is counted against by the global limiter, and how many it may make a minute.</summary>
public static class GlobalRateLimit
{
    public const int AnonymousPermitsPerMinute = 100;
    public const int SignedInPermitsPerMinute = 300;

    public static (string Key, int Permits) PartitionFor(HttpContext ctx)
    {
        var user = ctx.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            if (user.FindFirstValue(QrSessionClaims.TokenUse) == QrSessionClaims.TokenUseValue
                && user.FindFirstValue(QrSessionClaims.TableId) is { } tableId)
                return ($"table:{tableId}", SignedInPermitsPerMinute);

            var subject = user.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (subject is not null) return ($"user:{subject}", SignedInPermitsPerMinute);
        }

        return ($"ip:{ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown"}", AnonymousPermitsPerMinute);
    }
}
