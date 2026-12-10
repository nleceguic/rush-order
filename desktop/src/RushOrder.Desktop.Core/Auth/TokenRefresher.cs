using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Results;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Core.Auth;

public interface ITokenRefresher
{
    /// <summary>Returns an access token newer than <paramref name="staleAccessToken"/>, or null when
    /// the session cannot be renewed.</summary>
    Task<string?> RefreshAsync(string staleAccessToken, CancellationToken ct);
}

/// <summary>Renews the access token with at most one refresh request in flight. The API rotates
/// refresh tokens, so two parallel refreshes would race and the loser would be signed out; every
/// caller that sees a 401 at the same time waits for the same request instead.</summary>
public sealed class TokenRefresher : ITokenRefresher
{
    private readonly SessionState _session;
    private readonly Func<AuthApiClient> _authClient;
    private readonly ILogger<TokenRefresher> _logger;
    private readonly Lock _gate = new();
    private Task<string?>? _inFlight;

    /// <param name="authClient">Resolves a fresh typed client per refresh: this class is a singleton,
    /// and holding one typed client would pin its HTTP handler for the app's lifetime.</param>
    public TokenRefresher(SessionState session, Func<AuthApiClient> authClient, ILogger<TokenRefresher> logger)
    {
        _session = session;
        _authClient = authClient;
        _logger = logger;
    }

    public Task<string?> RefreshAsync(string staleAccessToken, CancellationToken ct)
    {
        lock (_gate)
        {
            var tokens = _session.Tokens;
            if (tokens is null) return Task.FromResult<string?>(null);

            // Another request already renewed the token after this one was sent.
            if (tokens.AccessToken != staleAccessToken) return Task.FromResult<string?>(tokens.AccessToken);

            _inFlight ??= RunAsync(tokens.RefreshToken);
            return _inFlight.WaitAsync(ct);
        }
    }

    private async Task<string?> RunAsync(string refreshToken)
    {
        // Leaves the lock before any work, so the finally below can never run before
        // _inFlight is assigned and leave a completed task cached for good.
        await Task.Yield();
        try
        {
            // Not tied to the first caller's token: the others share this request.
            var result = await _authClient().RefreshAsync(refreshToken, CancellationToken.None);
            if (result.IsSuccess)
            {
                var renewed = result.Value!;
                _session.UpdateTokens(new AuthTokens(renewed.AccessToken, renewed.RefreshToken, renewed.ExpiresAt));
                return renewed.AccessToken;
            }

            if (result.Error!.Kind is ApiErrorKind.Unauthorized or ApiErrorKind.Forbidden)
            {
                _logger.LogInformation("The refresh token was rejected; signing out");
                _session.SignOut();
            }
            else
            {
                _logger.LogWarning("Token refresh failed: {Kind} {Message}", result.Error.Kind, result.Error.Message);
            }
            return null;
        }
        finally
        {
            lock (_gate) _inFlight = null;
        }
    }
}
