using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Configuration;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Dashboard;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.Reservations;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Tables;

namespace RushOrder.Desktop.Avalonia.Tests.Support;

/// <summary>Real services over a <see cref="StubApi"/>, without the resilience pipeline, so a
/// failure reaches the caller on the first attempt.</summary>
public sealed class TestServices
{
    public static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    public StubApi Api { get; } = new();
    public SessionState Session { get; } = new();
    public ManualTimeProvider Time { get; } = new(Now);

    public AnalyticsApiClient Analytics() => new(Api.CreateClient(), NullLogger<AnalyticsApiClient>.Instance);

    public DashboardDataService Dashboard() => new(
        Analytics(),
        new TablesApiClient(Api.CreateClient(), NullLogger<TablesApiClient>.Instance),
        new ReservationsApiClient(Api.CreateClient(), NullLogger<ReservationsApiClient>.Instance),
        Session, Time);

    public RealtimeService Realtime()
    {
        var options = Options.Create(new ApiOptions { ApiBaseUrl = StubApi.BaseAddress });
        return new RealtimeService(Session, new ConnectivityService(Time), options, NullLoggerFactory.Instance);
    }

    /// <summary>A unreachable API: every call fails as if the connection were refused.</summary>
    public static TestServices Offline() => new() { Api = { Unreachable = true } };

    public TestServices WithDashboard(
        decimal revenueToday = 1250m, decimal revenueYesterday = 1000m,
        int pending = 3, int inProgress = 2, int completed = 1, int tables = 10)
    {
        // Like the API: with nothing sold yesterday both changes are reported as +100 %.
        var nothingYesterday = revenueYesterday == 0m;
        Api.OnData("api/v1/analytics/dashboard", new
        {
            revenue = new
            {
                today = revenueToday, yesterday = revenueYesterday,
                changePercent = nothingYesterday ? 100m : (revenueToday - revenueYesterday) / revenueYesterday * 100m,
            },
            orders = new { total = pending + inProgress + completed, pending, inProgress, completed },
            covers = new { total = 40, avgPerTable = 4m },
            avgTicket = new { value = 31.25m, changePercent = nothingYesterday ? 100m : 25m },
            topProducts = Array.Empty<object>(),
            tableOccupancy = new { percentage = 50m, avgDuration = 42.5 },
            activeAlerts = new[] { new { type = "Product", message = "Stock bajo: Rioja", severity = "Warning" } },
        });
        Api.OnData("api/v1/tables", Enumerable.Range(1, tables).Select(i => new
        {
            id = Guid.NewGuid(), restaurantId = Guid.Empty, name = $"Mesa {i}", capacity = 4, zone = (string?)null,
            qrCode = "", qrUrl = "", status = "Free", positionX = (double?)null, positionY = (double?)null,
            createdAt = Now,
        }).ToArray());
        return this;
    }
}
