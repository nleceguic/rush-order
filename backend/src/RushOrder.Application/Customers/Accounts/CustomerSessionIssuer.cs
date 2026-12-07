using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Customers.Accounts;

// Register, login and refresh all end the same way: a customer access token plus a
// rotating refresh token stored as a hash, tagged as a customer token.
public sealed class CustomerSessionIssuer
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

    private readonly IJwtTokenService _jwtTokenService;
    private readonly IRefreshTokenRepository _refreshTokenRepository;

    public CustomerSessionIssuer(IJwtTokenService jwtTokenService, IRefreshTokenRepository refreshTokenRepository)
    {
        _jwtTokenService = jwtTokenService;
        _refreshTokenRepository = refreshTokenRepository;
    }

    public async Task<CustomerTokenPair> IssueAsync(
        Customer customer,
        string? ipAddress,
        Guid? familyId,
        CancellationToken cancellationToken)
    {
        var access = _jwtTokenService.GenerateCustomerAccessToken(customer);
        var rawRefreshToken = _jwtTokenService.GenerateRefreshToken();

        await _refreshTokenRepository.AddAsync(
            RefreshToken.Create(
                userId: customer.Id,
                tokenHash: RefreshToken.HashToken(rawRefreshToken),
                expiresAt: DateTimeOffset.UtcNow.Add(RefreshTokenLifetime),
                createdByIp: ipAddress ?? "unknown",
                familyId: familyId,
                subject: TokenSubject.Customer),
            cancellationToken);

        return new CustomerTokenPair(access.Token, rawRefreshToken, access.ExpiresAt);
    }
}
