using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Core;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Storage;
using RushOrder.Desktop.Core.Tables;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Core;

/// <summary>Identical GETs in flight at the same time share one request to the API.</summary>
public sealed class RequestCoalescingTests : IDisposable
{
    private const string Eta = "api/v1/analytics/home/kitchen-pace";

    private readonly StubApi _api = new();
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string _dataDir = Path.Combine(Path.GetTempPath(), "rushorder-tests", Guid.NewGuid().ToString("N"));
    private readonly ServiceProvider _provider;

    public RequestCoalescingTests()
    {
        _api.OnAsync(Eta, async _ =>
        {
            await _release.Task;
            return StubApi.Data(new { averageMinutesToday = 17.5m, readyToday = 10, targetMinutes = 15, inKitchenNow = 0, overTargetNow = 0 });
        });
        _api.OnData("api/v1/tables", Array.Empty<object>());

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApiBaseUrl"] = StubApi.BaseAddress.AbsoluteUri,
            ["Http:Resilience:Retry:MaxRetryAttempts"] = "2",
            ["Http:Resilience:Retry:Delay"] = "00:00:00.001",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRushOrderCore(configuration, new AppDataPaths(_dataDir));
        services.ConfigureHttpClientDefaults(b => b.ConfigurePrimaryHttpMessageHandler(() => _api));
        _provider = services.BuildServiceProvider();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Concurrent_identical_GETs_share_one_request_and_each_gets_the_data()
    {
        var first = Analytics().GetKitchenPaceAsync(null, Ct);
        await RequestsReach(Eta, 1);
        var second = Analytics().GetKitchenPaceAsync(null, Ct);

        _release.SetResult();
        var results = await Task.WhenAll(first, second);

        Assert.All(results, r => Assert.Equal(17.5m, r.Value!.AverageMinutesToday));
        Assert.Single(_api.Requests, r => r.Path == Eta);
    }

    [Fact]
    public async Task A_caller_that_gives_up_does_not_cancel_the_shared_request()
    {
        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var gaveUp = Analytics().GetKitchenPaceAsync(null, leaving.Token);
        await RequestsReach(Eta, 1);
        var staying = Analytics().GetKitchenPaceAsync(null, Ct);

        await leaving.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gaveUp);
        _release.SetResult();

        Assert.True((await staying).IsSuccess);
        Assert.Single(_api.Requests, r => r.Path == Eta);
    }

    [Fact]
    public async Task A_GET_after_the_previous_one_finished_goes_to_the_API_again()
    {
        var tables = _provider.GetRequiredService<TablesApiClient>();

        await tables.GetTablesAsync(null, Ct);
        await tables.GetTablesAsync(null, Ct);

        Assert.Equal(2, _api.Requests.Count(r => r.Path == "api/v1/tables"));
    }

    [Fact]
    public async Task Concurrent_POSTs_are_never_merged()
    {
        var path = $"api/v1/orders/{Guid.Empty}/cancel";
        _api.OnAsync(path, async _ =>
        {
            await _release.Task;
            return StubApi.Data(new { });
        });
        var orders = _provider.GetRequiredService<OrdersApiClient>();

        var first = orders.CancelAsync(Guid.Empty, "Cliente se ha ido", Ct);
        var second = orders.CancelAsync(Guid.Empty, "Cliente se ha ido", Ct);
        await RequestsReach(path, 2);
        _release.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(2, _api.Requests.Count(r => r.Path == path));
    }

    private AnalyticsApiClient Analytics() => _provider.GetRequiredService<AnalyticsApiClient>();

    private async Task RequestsReach(string path, int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (_api.Requests.Count(r => r.Path == path) < count)
            await Task.Delay(10, timeout.Token);
    }

    public void Dispose()
    {
        _release.TrySetResult();
        _provider.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }
}
