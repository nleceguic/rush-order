using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Http;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Core;

public class ConnectivityTests
{
    private readonly ManualTimeProvider _time = new(TestServices.Now);
    private readonly StubApi _api = new();

    [Fact]
    public void Subscribers_get_the_current_snapshot_first()
    {
        var connectivity = new ConnectivityService(_time);
        var seen = new List<ConnectivitySnapshot>();

        using var _ = connectivity.Subscribe(new Observer(seen.Add));

        Assert.Equal([ConnectivitySnapshot.Initial], seen);
    }

    [Fact]
    public void A_report_that_changes_nothing_is_not_published()
    {
        var connectivity = new ConnectivityService(_time);
        var seen = new List<ConnectivitySnapshot>();
        using var _ = connectivity.Subscribe(new Observer(seen.Add));

        connectivity.ReportApiUnreachable();
        connectivity.ReportApiUnreachable();

        Assert.Equal(2, seen.Count);
        Assert.Equal(ApiConnectionStatus.Offline, seen[^1].Api);
    }

    [Fact]
    public void Disposing_the_subscription_stops_notifications()
    {
        var connectivity = new ConnectivityService(_time);
        var seen = new List<ConnectivitySnapshot>();
        var subscription = connectivity.Subscribe(new Observer(seen.Add));

        subscription.Dispose();
        connectivity.ReportRealtime(RealtimeConnectionStatus.Connected);

        Assert.Single(seen);
    }

    [Fact]
    public async Task A_successful_call_marks_the_API_online_and_synced_now()
    {
        var connectivity = new ConnectivityService(_time);
        _api.OnData("api/v1/analytics/home/kitchen-pace", new { averageMinutesToday = 12m, readyToday = 10, targetMinutes = 15, inKitchenNow = 0, overTargetNow = 0 });

        await Client(connectivity).GetKitchenPaceAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(ApiConnectionStatus.Online, connectivity.Current.Api);
        Assert.Equal(TestServices.Now, connectivity.Current.LastSyncedAt);
    }

    [Fact]
    public async Task An_error_status_proves_the_API_is_up_but_is_not_a_sync()
    {
        var connectivity = new ConnectivityService(_time);
        _api.On("api/v1/analytics/home/kitchen-pace", _ => StubApi.Status(HttpStatusCode.InternalServerError));

        await Client(connectivity).GetKitchenPaceAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(ApiConnectionStatus.Online, connectivity.Current.Api);
        Assert.Null(connectivity.Current.LastSyncedAt);
    }

    [Fact]
    public async Task A_refused_connection_marks_the_API_offline_and_keeps_the_last_sync_time()
    {
        var connectivity = new ConnectivityService(_time);
        connectivity.ReportApiReachable(synced: true);
        _time.Advance(TimeSpan.FromMinutes(1));
        _api.Unreachable = true;

        await Client(connectivity).GetKitchenPaceAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(ApiConnectionStatus.Offline, connectivity.Current.Api);
        Assert.Equal(TestServices.Now, connectivity.Current.LastSyncedAt);
    }

    private AnalyticsApiClient Client(ConnectivityService connectivity)
    {
        var handler = new ConnectivityTrackingHandler(connectivity) { InnerHandler = _api };
        return new AnalyticsApiClient(new HttpClient(handler) { BaseAddress = StubApi.BaseAddress },
            NullLogger<AnalyticsApiClient>.Instance);
    }

    private sealed class Observer(Action<ConnectivitySnapshot> onNext) : IObserver<ConnectivitySnapshot>
    {
        public void OnNext(ConnectivitySnapshot value) => onNext(value);
        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }
}
