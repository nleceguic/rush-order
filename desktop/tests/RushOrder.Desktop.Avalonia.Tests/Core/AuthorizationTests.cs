using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Auth;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;
using RushOrder.Desktop.Core.Session;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Core;

public class AuthorizationTests
{
    private const string KitchenPacePath = "api/v1/analytics/home/kitchen-pace";
    private const string RefreshPath = "api/v1/auth/refresh";

    private readonly StubApi _api = new();
    private readonly SessionState _session = new();
    private int _refreshCalls;

    public AuthorizationTests()
    {
        _session.SignIn(new UserInfo(Guid.NewGuid(), "ana@rincon.es", "Ana", "AR", "Manager"),
            new AuthTokens("old-access", "old-refresh", TestServices.Now));

        // Only the renewed token is accepted.
        _api.On(KitchenPacePath, r => r.Headers.Authorization?.Parameter == "new-access"
            ? StubApi.Data(new { averageMinutesToday = 12m, readyToday = 10, targetMinutes = 15, inKitchenNow = 0, overTargetNow = 0 })
            : StubApi.Status(HttpStatusCode.Unauthorized));
    }

    [Fact]
    public async Task Adds_the_bearer_token_of_the_session()
    {
        _session.UpdateTokens(new AuthTokens("new-access", "new-refresh", TestServices.Now));

        var result = await Client().GetKitchenPaceAsync(null, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal("new-access", _api.Requests.Single().BearerToken);
    }

    [Fact]
    public async Task On_401_renews_the_token_once_and_repeats_the_request()
    {
        AcceptRefresh();

        var result = await Client().GetKitchenPaceAsync(null, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, _refreshCalls);
        Assert.Equal(new AuthTokens("new-access", "new-refresh", TestServices.Now), _session.Tokens);
        Assert.Equal(["old-access", "new-access"],
            _api.Requests.Where(r => r.Path == KitchenPacePath).Select(r => r.BearerToken));
    }

    [Fact]
    public async Task Concurrent_401s_share_a_single_refresh_request()
    {
        var release = new TaskCompletionSource();
        AcceptRefresh(release.Task);
        var client = Client();

        var calls = Enumerable.Range(0, 5)
            .Select(_ => client.GetKitchenPaceAsync(null, TestContext.Current.CancellationToken))
            .ToList();
        // Let every call hit its 401 and queue on the refresh before it completes.
        await WaitUntil(() => _api.Requests.Count(r => r.Path == KitchenPacePath) == 5);
        release.SetResult();
        var results = await Task.WhenAll(calls);

        Assert.All(results, r => Assert.True(r.IsSuccess));
        Assert.Equal(1, _refreshCalls);
    }

    [Fact]
    public async Task A_rejected_refresh_signs_out_and_reports_Unauthorized()
    {
        _api.On(RefreshPath, _ =>
        {
            Interlocked.Increment(ref _refreshCalls);
            return StubApi.Status(HttpStatusCode.Unauthorized, "Refresh token revoked.");
        });

        var result = await Client().GetKitchenPaceAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(ApiErrorKind.Unauthorized, result.Error!.Kind);
        Assert.False(_session.IsAuthenticated);
        Assert.Equal(1, _refreshCalls);
    }

    [Fact]
    public async Task Without_a_session_the_request_goes_out_anonymous_and_no_refresh_is_tried()
    {
        _session.SignOut();

        var result = await Client().GetKitchenPaceAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(ApiErrorKind.Unauthorized, result.Error!.Kind);
        Assert.Null(_api.Requests.Single().BearerToken);
        Assert.Equal(0, _refreshCalls);
    }

    private void AcceptRefresh(Task? gate = null) =>
        _api.On(RefreshPath, _ =>
        {
            Interlocked.Increment(ref _refreshCalls);
            gate?.Wait(TestContext.Current.CancellationToken);
            return StubApi.Data(new { accessToken = "new-access", refreshToken = "new-refresh", expiresAt = TestServices.Now });
        });

    private AnalyticsApiClient Client()
    {
        var refresher = new TokenRefresher(_session,
            () => new AuthApiClient(_api.CreateClient(), NullLogger<AuthApiClient>.Instance),
            NullLogger<TokenRefresher>.Instance);
        var handler = new AuthorizationHandler(_session, refresher) { InnerHandler = _api };
        var http = new HttpClient(handler) { BaseAddress = StubApi.BaseAddress };
        return new AnalyticsApiClient(http, NullLogger<AnalyticsApiClient>.Instance);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met in time.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }
}
