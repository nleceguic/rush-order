using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Core;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Auth;
using RushOrder.Desktop.Core.Configuration;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Results;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Storage;
using RushOrder.Desktop.Core.Tables;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Core;

/// <summary>The clients as the app composes them: configuration, resilience, authorization
/// and connectivity handlers, with only the network replaced by <see cref="StubApi"/>.</summary>
public sealed class ServiceRegistrationTests : IDisposable
{
    private readonly StubApi _api = new();
    private readonly string _dataDir = Path.Combine(Path.GetTempPath(), "rushorder-tests", Guid.NewGuid().ToString("N"));
    private ServiceProvider? _provider;

    [Fact]
    public void ApiBaseUrl_is_the_only_address_setting()
    {
        var options = Provider(("ApiBaseUrl", "https://api.example.com/rush")).GetRequiredService<IOptions<ApiOptions>>().Value;

        Assert.Equal(new Uri("https://api.example.com/rush/"), options.BaseAddress);
        Assert.Equal(new Uri("https://api.example.com/rush/ws/restaurant"), options.RestaurantHubUrl);
    }

    [Fact]
    public void A_missing_ApiBaseUrl_fails_validation()
    {
        var provider = Provider(("ApiBaseUrl", null));

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<ApiOptions>>().Value);
    }

    [Fact]
    public void Every_area_client_resolves()
    {
        var provider = Provider();

        Assert.NotNull(provider.GetRequiredService<AuthApiClient>());
        Assert.NotNull(provider.GetRequiredService<OrdersApiClient>());
        Assert.NotNull(provider.GetRequiredService<TablesApiClient>());
        Assert.NotNull(provider.GetRequiredService<MenuApiClient>());
        Assert.NotNull(provider.GetRequiredService<AnalyticsApiClient>());
        Assert.NotNull(provider.GetRequiredService<KitchenApiClient>());
    }

    [Fact]
    public async Task A_GET_is_retried_on_a_transient_failure()
    {
        var attempts = 0;
        _api.On("api/v1/tables", _ => ++attempts == 1
            ? StubApi.Status(HttpStatusCode.ServiceUnavailable)
            : StubApi.Data(Array.Empty<object>()));

        var result = await Provider().GetRequiredService<TablesApiClient>()
            .GetTablesAsync(null, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task A_POST_is_not_retried()
    {
        var attempts = 0;
        _api.On($"api/v1/orders/{Guid.Empty}/cancel", _ =>
        {
            attempts++;
            return StubApi.Status(HttpStatusCode.ServiceUnavailable);
        });

        var result = await Provider().GetRequiredService<OrdersApiClient>()
            .CancelAsync(Guid.Empty, "Cliente se ha ido", TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task An_unreachable_API_surfaces_as_Offline_after_the_retries_and_updates_connectivity()
    {
        _api.Unreachable = true;
        var provider = Provider();

        var result = await provider.GetRequiredService<AnalyticsApiClient>()
            .GetKitchenPaceAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(ApiErrorKind.Offline, result.Error!.Kind);
        Assert.Equal(3, _api.Requests.Count); // the first attempt and two retries
        Assert.Equal(ApiConnectionStatus.Offline, provider.GetRequiredService<ConnectivityService>().Current.Api);
    }

    [Fact]
    public async Task The_authorization_handler_runs_on_area_clients_but_not_on_the_auth_client()
    {
        var provider = Provider();
        provider.GetRequiredService<SessionState>().SignIn(
            new UserInfo(Guid.NewGuid(), "ana@rincon.es", "Ana", "AR", "Manager"),
            new AuthTokens("access", "refresh", TestServices.Now));
        _api.OnData("api/v1/tables", Array.Empty<object>());

        await provider.GetRequiredService<TablesApiClient>().GetTablesAsync(null, TestContext.Current.CancellationToken);
        await provider.GetRequiredService<AuthApiClient>().RefreshAsync("refresh", TestContext.Current.CancellationToken);

        Assert.Equal("access", _api.Requests.Single(r => r.Path == "api/v1/tables").BearerToken);
        Assert.Null(_api.Requests.Single(r => r.Path == "api/v1/auth/refresh").BearerToken);
    }

    private ServiceProvider Provider(params (string Key, string? Value)[] overrides)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ApiBaseUrl"] = StubApi.BaseAddress.AbsoluteUri,
            ["Http:Resilience:Retry:MaxRetryAttempts"] = "2",
            ["Http:Resilience:Retry:Delay"] = "00:00:00.001",
            ["Http:Resilience:Retry:UseJitter"] = "false",
        };
        foreach (var (key, value) in overrides) settings[key] = value;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRushOrderCore(configuration, new AppDataPaths(_dataDir));
        services.ConfigureHttpClientDefaults(b => b.ConfigurePrimaryHttpMessageHandler(() => _api));
        _provider = services.BuildServiceProvider();
        return _provider;
    }

    public void Dispose()
    {
        _provider?.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }
}
