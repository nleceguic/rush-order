using RushOrder.Application.Auth.DTOs;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Auth;

/// <summary>Issues the access and refresh token pair a staff member gets however they signed in.</summary>
internal static class StaffSession
{
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

    public static async Task<LoginResult> IssueAsync(
        User user,
        string? ipAddress,
        IJwtTokenService jwtTokenService,
        IRefreshTokenRepository refreshTokenRepository,
        CancellationToken cancellationToken,
        Guid? terminalId = null)
    {
        var rawRefreshToken = jwtTokenService.GenerateRefreshToken();
        var accessToken = jwtTokenService.GenerateAccessToken(user, user.TenantId, terminalId);

        var refreshToken = RefreshToken.Create(
            userId: user.Id,
            tokenHash: RefreshToken.HashToken(rawRefreshToken),
            expiresAt: DateTimeOffset.UtcNow.Add(RefreshTokenLifetime),
            createdByIp: ipAddress ?? "unknown",
            terminalId: terminalId);
        await refreshTokenRepository.AddAsync(refreshToken, cancellationToken);

        return new LoginResult(
            RequiresMfa: false,
            TempToken: null,
            Tokens: new TokenPairDto(accessToken.Token, rawRefreshToken, accessToken.ExpiresAt),
            User: new UserInfoDto(user.Id, user.Email.Value, user.Role.ToString(), user.RestaurantIds));
    }
}
