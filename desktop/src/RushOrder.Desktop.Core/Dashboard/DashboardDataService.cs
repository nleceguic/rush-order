using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Reservations;
using RushOrder.Desktop.Core.Results;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Tables;

namespace RushOrder.Desktop.Core.Dashboard;

/// <param name="OrdersPending">Orders nobody has accepted yet.</param>
/// <param name="OrdersInProgress">Confirmed, being prepared or ready to serve: the API counts
/// them together.</param>
/// <param name="AvgTicketChangePercent">Null when nothing was sold yesterday: there is nothing
/// to compare with.</param>
public sealed record DashboardKpi(
    decimal RevenueToday,
    decimal RevenueYesterday,
    IReadOnlyList<decimal> RevenueByHour,
    int OrdersPending,
    int OrdersInProgress,
    int TablesOccupied,
    int TablesTotal,
    double AvgOccupancyMinutes,
    decimal AvgTicketToday,
    decimal? AvgTicketChangePercent);

public enum AlertSeverity { Info, Warning, Critical }

public sealed record AlertDto(
    Guid Id,
    string Message,
    AlertSeverity Severity,
    string? ResourceId,
    string ResourceType,
    DateTimeOffset OccurredAt);

public sealed record ReservationDto(
    Guid Id,
    string CustomerName,
    int PartySize,
    DateTimeOffset ReservationTime,
    string? Notes);

/// <summary>Shapes the analytics, tables and reservations endpoints into what the dashboard
/// widgets show. A failure of any call it depends on fails the whole result: a widget shows an
/// error rather than a figure computed from partial data.</summary>
public sealed class DashboardDataService
{
    private const int UpcomingReservationCount = 3;

    private readonly AnalyticsApiClient _analytics;
    private readonly TablesApiClient _tables;
    private readonly ReservationsApiClient _reservations;
    private readonly SessionState _session;
    private readonly TimeProvider _time;

    public DashboardDataService(
        AnalyticsApiClient analytics, TablesApiClient tables, ReservationsApiClient reservations,
        SessionState session, TimeProvider time)
    {
        _analytics = analytics;
        _tables = tables;
        _reservations = reservations;
        _session = session;
        _time = time;
    }

    public async Task<Result<DashboardKpi>> GetKpiAsync(CancellationToken ct = default)
    {
        var restaurantId = _session.CurrentRestaurant?.Id;
        var stats = await _analytics.GetDashboardAsync(restaurantId, ct);
        if (!stats.IsSuccess) return Result<DashboardKpi>.Fail(stats.Error!);

        var tables = await _tables.GetTablesAsync(restaurantId, ct);
        if (!tables.IsSuccess) return Result<DashboardKpi>.Fail(tables.Error!);

        return Result<DashboardKpi>.Ok(MapKpi(stats.Value!, tables.Value!.Count));
    }

    public async Task<Result<IReadOnlyList<AlertDto>>> GetAlertsAsync(CancellationToken ct = default)
    {
        var stats = await _analytics.GetDashboardAsync(_session.CurrentRestaurant?.Id, ct);
        var now = _time.GetLocalNow();
        return stats.Map<IReadOnlyList<AlertDto>>(dto => dto.ActiveAlerts
            .Select(a => new AlertDto(
                Guid.NewGuid(), a.Message,
                Enum.TryParse<AlertSeverity>(a.Severity, ignoreCase: true, out var severity) ? severity : AlertSeverity.Info,
                null, a.Type, now))
            .ToList());
    }

    public async Task<Result<IReadOnlyList<ReservationDto>>> GetUpcomingReservationsAsync(CancellationToken ct = default)
    {
        var now = _time.GetLocalNow();
        var today = new DateTimeOffset(now.Date, now.Offset);
        var rows = await _reservations.GetReservationsAsync(_session.CurrentRestaurant?.Id, today, ct);
        return rows.Map<IReadOnlyList<ReservationDto>>(list => list
            .Where(r => r.ReservedAt >= now && r.Status != "Cancelled")
            .OrderBy(r => r.ReservedAt)
            .Take(UpcomingReservationCount)
            .Select(r => new ReservationDto(r.Id, r.GuestName, r.PartySize, r.ReservedAt, r.Notes))
            .ToList());
    }

    private static DashboardKpi MapKpi(DashboardStatsDto dto, int tablesTotal)
    {
        var occupied = (int)Math.Round(dto.TableOccupancy.Percentage / 100m * tablesTotal);
        // With no sales yesterday the API reports +100 %, a change measured against nothing.
        var nothingSoldYesterday = dto.Revenue.Yesterday == 0m;

        return new DashboardKpi(
            dto.Revenue.Today, dto.Revenue.Yesterday, [],
            dto.Orders.Pending, dto.Orders.InProgress,
            occupied, tablesTotal, dto.TableOccupancy.AvgDuration,
            dto.AvgTicket.Value, nothingSoldYesterday ? null : dto.AvgTicket.ChangePercent);
    }
}
