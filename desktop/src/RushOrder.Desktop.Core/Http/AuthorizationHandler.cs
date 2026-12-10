using System.Net;
using System.Net.Http.Headers;
using RushOrder.Desktop.Core.Auth;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Core.Http;

/// <summary>Adds the bearer token and, when the API answers 401, renews it once and repeats the
/// request. Sits inside the resilience pipeline so every retry attempt reads the current token.</summary>
public sealed class AuthorizationHandler : DelegatingHandler
{
    private readonly SessionState _session;
    private readonly ITokenRefresher _refresher;

    public AuthorizationHandler(SessionState session, ITokenRefresher refresher)
    {
        _session = session;
        _refresher = refresher;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var token = _session.Tokens?.AccessToken;
        if (token is null) return await base.SendAsync(request, ct);

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await base.SendAsync(request, ct);
        if (response.StatusCode != HttpStatusCode.Unauthorized) return response;

        var renewed = await _refresher.RefreshAsync(token, ct);
        if (renewed is null) return response;

        response.Dispose();
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", renewed);
        return await base.SendAsync(request, ct);
    }
}
