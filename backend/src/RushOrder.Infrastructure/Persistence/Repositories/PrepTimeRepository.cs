using Dapper;
using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class PrepTimeRepository : IPrepTimeRepository
{
    private readonly string _connectionString;

    // How long each order took, from being placed to the first time it was ready. Counted from the
    // order being placed, not from Preparing: the kitchen screen shows an order as soon as it is
    // placed, and the kitchen can mark a new order ready in one go, which records Confirmed,
    // Preparing and Ready in the same instant. A recalled order counts its first time ready.
    private const string SpansSql = """
        SELECT h."OrderId" AS order_id, MIN(h."ChangedAt") FILTER (WHERE h."FromStatus" IS NULL) AS placed_at,
               MIN(h."ChangedAt") FILTER (WHERE h."ToStatus" = 'Ready') AS ready_at
        FROM order_status_history h
        WHERE h."TenantId" = @tenantId AND h."RestaurantId" = @restaurantId
        GROUP BY h."OrderId"
        HAVING MIN(h."ChangedAt") FILTER (WHERE h."FromStatus" IS NULL) IS NOT NULL
           AND MIN(h."ChangedAt") FILTER (WHERE h."ToStatus" = 'Ready') IS NOT NULL
        """;

    public PrepTimeRepository(AppDbContext context)
    {
        _connectionString = context.Database.GetConnectionString()!;
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> GetAveragePrepMinutesAsync(
        Guid tenantId, Guid restaurantId, IReadOnlyCollection<Guid> productIds,
        DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0) return new Dictionary<Guid, decimal>();

        await using var conn = await TenantConnection.OpenAsync(_connectionString, tenantId, cancellationToken);

        const string sql = $$"""
            WITH prep_times AS (
                SELECT order_id, ready_at - placed_at AS duration
                FROM ({{SpansSql}}) spans
                WHERE placed_at >= @since
            ),
            order_products AS (
                SELECT o."Id" AS order_id, (item->>'ProductId')::uuid AS product_id
                FROM orders o, jsonb_array_elements(o.items) AS item
                WHERE o."TenantId" = @tenantId AND o."RestaurantId" = @restaurantId
            )
            SELECT
                op.product_id                                        AS ProductId,
                AVG(EXTRACT(EPOCH FROM pt.duration) / 60.0)::numeric  AS AvgMinutes
            FROM prep_times pt
            JOIN order_products op ON op.order_id = pt.order_id
            WHERE op.product_id = ANY(@productIds)
            GROUP BY op.product_id
            """;

        var rows = await conn.QueryAsync<(Guid ProductId, decimal AvgMinutes)>(
            new CommandDefinition(sql,
                new { tenantId, restaurantId, since, productIds = productIds.ToArray() },
                cancellationToken: cancellationToken));

        return rows.ToDictionary(r => r.ProductId, r => r.AvgMinutes);
    }

    public async Task<int> GetOrdersInPreparationCountAsync(
        Guid tenantId, Guid restaurantId, CancellationToken cancellationToken = default)
    {
        await using var conn = await TenantConnection.OpenAsync(_connectionString, tenantId, cancellationToken);

        const string sql = """
            SELECT COUNT(*)
            FROM orders
            WHERE "TenantId" = @tenantId AND "RestaurantId" = @restaurantId
              AND "Status" IN ('Confirmed', 'Preparing')
            """;

        return await conn.QuerySingleAsync<int>(
            new CommandDefinition(sql, new { tenantId, restaurantId }, cancellationToken: cancellationToken));
    }

    public async Task<decimal?> GetRecentAveragePrepMinutesAsync(
        Guid tenantId, Guid restaurantId, int take = 10, CancellationToken cancellationToken = default)
    {
        await using var conn = await TenantConnection.OpenAsync(_connectionString, tenantId, cancellationToken);

        const string sql = $$"""
            WITH recent_prep AS (
                SELECT ready_at - placed_at AS duration
                FROM ({{SpansSql}}) spans
                ORDER BY ready_at DESC
                LIMIT @take
            )
            SELECT AVG(EXTRACT(EPOCH FROM duration) / 60.0)::numeric FROM recent_prep
            """;

        return await conn.QuerySingleOrDefaultAsync<decimal?>(
            new CommandDefinition(sql, new { tenantId, restaurantId, take }, cancellationToken: cancellationToken));
    }
}
