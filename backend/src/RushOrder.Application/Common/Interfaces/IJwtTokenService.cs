using System.Security.Claims;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Common.Interfaces;

public record AccessTokenResult(string Token, string Jti, DateTimeOffset ExpiresAt);

public interface IJwtTokenService
{
    // terminalId is set for a PIN sign-in, and ends up in the StaffClaims.TerminalId claim.
    AccessTokenResult GenerateAccessToken(User user, Guid tenantId, Guid? terminalId = null);

    // Signed for a separate audience, so the staff API never accepts it.
    AccessTokenResult GenerateCustomerAccessToken(Customer customer);
    AccessTokenResult GenerateImpersonationToken(Guid adminUserId, string adminEmail, Guid targetTenantId);
    AccessTokenResult GenerateQrSessionToken(Table table);
    string GenerateRefreshToken();
    ClaimsPrincipal? ValidateToken(string token);
}
