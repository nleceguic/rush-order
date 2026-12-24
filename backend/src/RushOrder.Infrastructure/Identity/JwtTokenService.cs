using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Security;
using RushOrder.Domain.Entities;
using RushOrder.Infrastructure.Settings;

namespace RushOrder.Infrastructure.Identity;

public sealed class JwtTokenService : IJwtTokenService
{
    private readonly IRsaKeyProvider _rsaKeyProvider;
    private readonly JwtSettings _settings;

    public JwtTokenService(IRsaKeyProvider rsaKeyProvider, IOptions<JwtSettings> settings)
    {
        _rsaKeyProvider = rsaKeyProvider;
        _settings = settings.Value;
    }

    public AccessTokenResult GenerateAccessToken(User user, Guid tenantId, Guid? terminalId = null)
    {
        var jti = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(_settings.AccessTokenExpirationMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email.Value),
            new(JwtRegisteredClaimNames.Jti, jti),
            new(JwtRegisteredClaimNames.Iat, now.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
            new(ClaimTypes.Role, user.Role.ToString()),
            new("tid", tenantId.ToString()),
            new("restaurant_ids", System.Text.Json.JsonSerializer.Serialize(user.RestaurantIds))
        };
        if (terminalId is { } terminal)
            claims.Add(new(StaffClaims.TerminalId, terminal.ToString()));

        var signingKey = new RsaSecurityKey(_rsaKeyProvider.GetPrivateKey());
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256);

        var tokenDescriptor = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: credentials);

        var token = new JwtSecurityTokenHandler().WriteToken(tokenDescriptor);
        return new AccessTokenResult(token, jti, expires);
    }

    public AccessTokenResult GenerateCustomerAccessToken(Customer customer)
    {
        var jti = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(_settings.AccessTokenExpirationMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, customer.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, jti),
            new(JwtRegisteredClaimNames.Iat, now.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
            new(ClaimTypes.Role, CustomerAuthentication.Role),
            new("tid", customer.TenantId.ToString())
        };
        if (customer.Email is not null)
            claims.Add(new(JwtRegisteredClaimNames.Email, customer.Email.Value));

        var credentials = new SigningCredentials(
            new RsaSecurityKey(_rsaKeyProvider.GetPrivateKey()), SecurityAlgorithms.RsaSha256);

        var tokenDescriptor = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.CustomerAudience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: credentials);

        return new AccessTokenResult(new JwtSecurityTokenHandler().WriteToken(tokenDescriptor), jti, expires);
    }

    public AccessTokenResult GenerateImpersonationToken(Guid adminUserId, string adminEmail, Guid targetTenantId)
    {
        var jti = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(10);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, adminUserId.ToString()),
            new(JwtRegisteredClaimNames.Email, adminEmail),
            new(JwtRegisteredClaimNames.Jti, jti),
            new(JwtRegisteredClaimNames.Iat, now.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
            new(ClaimTypes.Role, "Admin"),
            new("tid", targetTenantId.ToString()),
            new("impersonating", targetTenantId.ToString()),
            new("restaurant_ids", "[]")
        };

        var signingKey = new RsaSecurityKey(_rsaKeyProvider.GetPrivateKey());
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256);

        var tokenDescriptor = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: credentials);

        var token = new JwtSecurityTokenHandler().WriteToken(tokenDescriptor);
        return new AccessTokenResult(token, jti, expires);
    }

    public AccessTokenResult GenerateQrSessionToken(Table table)
    {
        var jti = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(_settings.QrSessionTokenExpirationMinutes);

        // No subject and no role: [Authorize(Roles = ...)] rejects it, and the default policy
        // rejects it through token_use, so it only opens the endpoints that ask for a table session.
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Jti, jti),
            new(JwtRegisteredClaimNames.Iat, now.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
            new("tid", table.TenantId.ToString()),
            new(QrSessionClaims.TokenUse, QrSessionClaims.TokenUseValue),
            new(QrSessionClaims.RestaurantId, table.RestaurantId.ToString()),
            new(QrSessionClaims.TableId, table.Id.ToString()),
            new(QrSessionClaims.QrFingerprint, QrSessionClaims.Fingerprint(table.QrCode))
        };

        var signingKey = new RsaSecurityKey(_rsaKeyProvider.GetPrivateKey());
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256);

        var tokenDescriptor = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: credentials);

        var token = new JwtSecurityTokenHandler().WriteToken(tokenDescriptor);
        return new AccessTokenResult(token, jti, expires);
    }

    public string GenerateRefreshToken()
    {
        var bytes = new byte[64];
        RandomNumberGenerator.Fill(bytes);
        return Base64UrlEncoder.Encode(bytes);
    }

    public ClaimsPrincipal? ValidateToken(string token)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler();
            return handler.ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = _settings.Issuer,
                ValidateAudience = true,
                ValidAudience = _settings.Audience,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new RsaSecurityKey(_rsaKeyProvider.GetPublicKey()),
                ClockSkew = TimeSpan.Zero
            }, out _);
        }
        catch
        {
            return null;
        }
    }
}
