using Dapper;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RushOrder.Application.Analytics.DTOs;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class HomeAnalyticsRepository : IHomeAnalyticsRepository
{
    // Kept in one place so the summary counts and the active order list cannot disagree.
    private const string ActiveStatuses = "('Pending','Confirmed','Preparing','Ready','Served')";

    private readonly string _connectionString;
    private readonly ICurrentTenantService _tenant;

    public HomeAnalyticsRepository(AppDbContext context, ICurrentTenantService tenant)
    {
        _connectionString = context.Database.GetConnectionString()!;
        _tenant = tenant;
    }

    public async Task<HomeSummaryRow> GetSummaryAsync(
        Guid restaurantId, SalesWindows windows, CancellationToken cancellationToken = default)
    {
        const string sql = $"""
            WITH sales AS (
                SELECT
                    COALESCE(SUM(total_amount) FILTER (WHERE "CreatedAt" >= @todayStart    AND "CreatedAt" < @todayEnd), 0)    AS sales_today,
                    COUNT(*)                  FILTER (WHERE "CreatedAt" >= @todayStart    AND "CreatedAt" < @todayEnd)        AS orders_today,
                    COALESCE(SUM(total_amount) FILTER (WHERE "CreatedAt" >= @lastWeekStart AND "CreatedAt" < @lastWeekEnd), 0) AS sales_last_week,
                    COALESCE(SUM(total_amount) FILTER (WHERE "CreatedAt" >= @baselineStart AND "CreatedAt" < @baselineEnd), 0) AS baseline_revenue,
                    COUNT(*)                  FILTER (WHERE "CreatedAt" >= @baselineStart AND "CreatedAt" < @baselineEnd)     AS baseline_orders
                FROM orders
                WHERE "TenantId" = @tenantId AND "RestaurantId" = @restaurantId
                  AND "Status" <> 'Cancelled'
                  AND "CreatedAt" >= LEAST(@baselineStart, @lastWeekStart) AND "CreatedAt" < @todayEnd
            ),
            active AS (
                SELECT
                    COUNT(*) FILTER (WHERE "Status" = 'Pending')                    AS new_orders,
                    COUNT(*) FILTER (WHERE "Status" IN ('Confirmed','Preparing'))   AS in_kitchen,
                    COUNT(*) FILTER (WHERE "Status" = 'Ready')                      AS ready,
                    COUNT(*) FILTER (WHERE "Status" = 'Served')                     AS served
                FROM orders
                WHERE "TenantId" = @tenantId AND "RestaurantId" = @restaurantId
                  AND "Status" IN {ActiveStatuses}
            ),
            seating AS (
                SELECT
                    COUNT(*) FILTER (WHERE "Status" = 'Occupied') AS occupied,
                    COUNT(*)                                       AS total
                FROM tables
                WHERE "TenantId" = @tenantId AND "RestaurantId" = @restaurantId
            )
            SELECT
                s.sales_today       AS SalesToday,
                s.orders_today      AS OrdersToday,
                s.sales_last_week   AS SalesLastWeek,
                s.baseline_revenue  AS BaselineRevenue,
                s.baseline_orders   AS BaselineOrders,
                a.new_orders        AS NewOrders,
                a.in_kitchen        AS InKitchenOrders,
                a.ready             AS ReadyOrders,
                a.served            AS ServedOrders,
                t.occupied          AS TablesOccupied,
                t.total             AS TablesTotal
            FROM sales s, active a, seating t
            """;

        await using var conn = await OpenAsync(cancellationToken);
        return await conn.QuerySingleAsync<HomeSummaryRow>(new CommandDefinition(sql, new
        {
            tenantId = TenantId,
            restaurantId,
            todayStart = windows.TodayStart.UtcDateTime,
            todayEnd = windows.TodayEnd.UtcDateTime,
            lastWeekStart = windows.LastWeekStart.UtcDateTime,
            lastWeekEnd = windows.LastWeekEnd.UtcDateTime,
            baselineStart = windows.BaselineStart.UtcDateTime,
            baselineEnd = windows.BaselineEnd.UtcDateTime,
        }, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<ActiveOrderRow>> GetActiveOrdersAsync(
        Guid restaurantId, CancellationToken cancellationToken = default)
    {
        const string sql = $"""
            SELECT o."Id", o."OrderNumber", COALESCE(t."Name", '') AS TableName, o."Status", o."CreatedAt"
            FROM orders o
            LEFT JOIN tables t ON t."Id" = o."TableId" AND t."TenantId" = @tenantId
            WHERE o."TenantId" = @tenantId AND o."RestaurantId" = @restaurantId
              AND o."Status" IN {ActiveStatuses}
            ORDER BY o."CreatedAt" DESC
            """;

        await using var conn = await OpenAsync(cancellationToken);
        var rows = await conn.QueryAsync<ActiveOrderRow>(new CommandDefinition(
            sql, new { tenantId = TenantId, restaurantId }, cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<IReadOnlyList<ActiveOrderItemRow>> GetOrderItemsAsync(
        IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default)
    {
        if (orderIds.Count == 0) return [];

        // EF Core writes the owned items under their CLR property names.
        const string sql = """
            SELECT o."Id" AS OrderId, item.value->>'Name' AS Name, (item.value->>'Quantity')::int AS Quantity
            FROM orders o
            CROSS JOIN LATERAL jsonb_array_elements(o.items) WITH ORDINALITY AS item(value, position)
            WHERE o."TenantId" = @tenantId AND o."Id" = ANY(@orderIds)
            ORDER BY o."Id", item.position
            """;

        await using var conn = await OpenAsync(cancellationToken);
        var rows = await conn.QueryAsync<ActiveOrderItemRow>(new CommandDefinition(
            sql, new { tenantId = TenantId, orderIds = orderIds.ToArray() }, cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<IReadOnlyList<ActiveAlertDto>> GetAlertsAsync(
        Guid restaurantId, CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenAsync(cancellationToken);
        return await AnalyticsRepository.GetActiveAlertsForRestaurantAsync(conn, restaurantId, TenantId, cancellationToken);
    }

    public async Task<ReadyTimesRow> GetReadyTimesAsync(
        Guid restaurantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
    {
        // An order can go back and forth; it counts once, at the first time it was ready.
        const string sql = """
            WITH first_ready AS (
                SELECT "OrderId", MIN("ChangedAt") AS ready_at
                FROM order_status_history
                WHERE "TenantId" = @tenantId AND "RestaurantId" = @restaurantId AND "ToStatus" = 'Ready'
                GROUP BY "OrderId"
            )
            SELECT
                AVG(EXTRACT(EPOCH FROM (r.ready_at - o."CreatedAt")) / 60.0)::numeric AS AverageMinutes,
                COUNT(*)                                                              AS Orders
            FROM first_ready r
            JOIN orders o ON o."Id" = r."OrderId" AND o."TenantId" = @tenantId
            WHERE r.ready_at >= @from AND r.ready_at < @to
            """;

        await using var conn = await OpenAsync(cancellationToken);
        return await conn.QuerySingleAsync<ReadyTimesRow>(new CommandDefinition(sql, new
        {
            tenantId = TenantId, restaurantId, from = from.UtcDateTime, to = to.UtcDateTime,
        }, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<LowStockRow>> GetLowStockAsync(
        Guid restaurantId, int threshold, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT "Id" AS ProductId, "Name", "StockQuantity", "IsAvailable"
            FROM products
            WHERE "TenantId" = @tenantId AND "RestaurantId" = @restaurantId
              AND "StockTracking" = true
              AND "StockQuantity" <= @threshold
            ORDER BY "StockQuantity", "Name"
            """;

        await using var conn = await OpenAsync(cancellationToken);
        var rows = await conn.QueryAsync<LowStockRow>(new CommandDefinition(
            sql, new { tenantId = TenantId, restaurantId, threshold }, cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<IReadOnlyList<HourlyUnitsRow>> GetUnitsSoldByHourAsync(
        Guid restaurantId, DateTimeOffset from, DateTimeOffset to, string timezone,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                EXTRACT(HOUR FROM o."CreatedAt" AT TIME ZONE @timezone)::int AS Hour,
                SUM((item->>'Quantity')::int)::int                            AS Units
            FROM orders o, jsonb_array_elements(o.items) AS item
            WHERE o."TenantId" = @tenantId AND o."RestaurantId" = @restaurantId
              AND o."Status" <> 'Cancelled'
              AND o."CreatedAt" >= @from AND o."CreatedAt" < @to
            GROUP BY 1
            ORDER BY 1
            """;

        await using var conn = await OpenAsync(cancellationToken);
        var rows = await conn.QueryAsync<HourlyUnitsRow>(new CommandDefinition(sql, new
        {
            tenantId = TenantId, restaurantId, from = from.UtcDateTime, to = to.UtcDateTime, timezone,
        }, cancellationToken: cancellationToken));
        return rows.ToList();
    }

    private Guid TenantId => _tenant.TenantId ?? throw new UnauthorizedAccessException("Tenant context is required.");

    private Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken) =>
        TenantConnection.OpenAsync(_connectionString, TenantId, cancellationToken);
}
