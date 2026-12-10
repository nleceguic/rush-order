using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Auth;

/// <summary>The auth endpoints. Registered without <see cref="AuthorizationHandler"/>: the token
/// refresh goes through this client, and a 401 on it must not trigger another refresh.</summary>
public sealed class AuthApiClient : ApiClientBase
{
    public AuthApiClient(HttpClient http, ILogger<AuthApiClient> logger) : base(http, logger) { }

    public Task<Result<LoginResponse>> LoginAsync(string email, string password, CancellationToken ct = default) =>
        SendAsync<LoginResponse>(HttpMethod.Post, "api/v1/auth/login", new { email, password }, ct);

    public Task<Result<LoginResponse>> VerifyMfaAsync(string tempToken, string code, CancellationToken ct = default) =>
        SendAsync<LoginResponse>(HttpMethod.Post, "api/v1/auth/mfa/verify", new { tempToken, code }, ct);

    public Task<Result<TokenResponse>> RefreshAsync(string refreshToken, CancellationToken ct = default) =>
        SendAsync<TokenResponse>(HttpMethod.Post, "api/v1/auth/refresh", new { refreshToken }, ct);

    public Task<Result<Unit>> LogoutAsync(string accessToken, string refreshToken, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Post, "api/v1/auth/logout", new { refreshToken }, ct, accessToken);

    /// <summary>The restaurants of the signed-in user's tenant; called right after sign-in, before
    /// the session holds the token the other clients would read.</summary>
    public Task<Result<IReadOnlyList<RestaurantDto>>> GetRestaurantsAsync(string accessToken, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<RestaurantDto>>("api/v1/restaurants", ct, accessToken);
}
