using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class OrderRepository : Repository<Order>, IOrderRepository
{
    public OrderRepository(AppDbContext context) : base(context) { }

    public async Task<Order?> GetByOrderNumberAsync(string orderNumber, CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber, cancellationToken);

    public async Task<Order?> GetByIdPublicAsync(Guid id, CancellationToken cancellationToken = default)
        => await DbSet
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Order>> GetRecentByCustomerAsync(
        Guid customerId,
        int count,
        CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.CreatedAt)
            .Take(count)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Order>> GetActiveByRestaurantAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .Where(o => o.RestaurantId == restaurantId
                && o.Status != OrderStatus.Paid
                && o.Status != OrderStatus.Cancelled)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Order>> GetByTableAsync(
        Guid tableId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .Where(o => o.TableId == tableId && o.CreatedAt >= from && o.CreatedAt <= to)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<int> GetNextSequenceNumberAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default)
    {
        var yearStart = new DateTimeOffset(DateTimeOffset.UtcNow.Year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var count = await DbSet
            .IgnoreQueryFilters()
            .CountAsync(o => o.RestaurantId == restaurantId && o.CreatedAt >= yearStart, cancellationToken);
        return count + 1;
    }

    public async Task<Order?> FindByClientRequestAsync(
        Guid tenantId,
        Guid clientRequestId,
        CancellationToken cancellationToken = default)
    {
        if (Context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A request can only be held inside a transaction.");

        await Context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"order:{tenantId}:{clientRequestId}"}, 0))",
            cancellationToken);
        return await DbSet
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.TenantId == tenantId && o.ClientRequestId == clientRequestId, cancellationToken);
    }

    public async Task<IReadOnlyList<Order>> GetPagedByRestaurantAsync(
        Guid restaurantId,
        OrderStatus? status,
        DateTimeOffset? dateFrom,
        DateTimeOffset? dateTo,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = DbSet
            .AsNoTracking()
            .Where(o => o.RestaurantId == restaurantId);

        if (status.HasValue) query = query.Where(o => o.Status == status.Value);
        if (dateFrom.HasValue) query = query.Where(o => o.CreatedAt >= dateFrom.Value);
        if (dateTo.HasValue) query = query.Where(o => o.CreatedAt <= dateTo.Value);

        return await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> CountByRestaurantAsync(
        Guid restaurantId,
        OrderStatus? status,
        DateTimeOffset? dateFrom,
        DateTimeOffset? dateTo,
        CancellationToken cancellationToken = default)
    {
        var query = DbSet
            .AsNoTracking()
            .Where(o => o.RestaurantId == restaurantId);

        if (status.HasValue) query = query.Where(o => o.Status == status.Value);
        if (dateFrom.HasValue) query = query.Where(o => o.CreatedAt >= dateFrom.Value);
        if (dateTo.HasValue) query = query.Where(o => o.CreatedAt <= dateTo.Value);

        return await query.CountAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Order>> GetActiveByTableAsync(
        Guid tableId,
        CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .Where(o => o.TableId == tableId
                && o.PaidAt == null
                && o.Status != OrderStatus.Paid
                && o.Status != OrderStatus.Cancelled)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Order>> GetOpenByTableAsync(
        Guid tableId,
        CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .Where(o => o.TableId == tableId
                && o.Status != OrderStatus.Paid
                && o.Status != OrderStatus.Cancelled)
            .OrderBy(o => o.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<bool> HasOpenOrdersOnTableAsync(
        Guid tenantId,
        Guid tableId,
        CancellationToken cancellationToken = default)
    {
        var openInDatabase = await DbSet
            .IgnoreQueryFilters()
            .Where(o => o.TenantId == tenantId
                && o.TableId == tableId
                && o.Status != OrderStatus.Paid
                && o.Status != OrderStatus.Cancelled)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);

        // The order being closed is still open in the database until the save its handlers run in.
        return openInDatabase.Any(id =>
            DbSet.Local.FirstOrDefault(o => o.Id == id) is not { } tracked
            || tracked.Status is not (OrderStatus.Paid or OrderStatus.Cancelled));
    }

    public async Task<bool> HasUnpaidOrdersOnTableAsync(
        Guid tenantId,
        Guid tableId,
        CancellationToken cancellationToken = default)
    {
        var unpaidInDatabase = await UnpaidOnTable(tenantId, tableId)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);

        // Settling a bill pays several orders in one save, and its handlers run before that save:
        // an order the database still lists as unpaid may already be paid in memory.
        return unpaidInDatabase.Any(id =>
            DbSet.Local.FirstOrDefault(o => o.Id == id) is not { } tracked
            || (!tracked.IsPaid && tracked.Status != OrderStatus.Cancelled));
    }

    public async Task<IReadOnlyList<Order>> GetUnpaidByTableAsync(
        Guid tenantId,
        Guid tableId,
        CancellationToken cancellationToken = default)
        => await UnpaidOnTable(tenantId, tableId)
            .OrderBy(o => o.CreatedAt)
            .ToListAsync(cancellationToken);

    private IQueryable<Order> UnpaidOnTable(Guid tenantId, Guid tableId)
        => DbSet
            .IgnoreQueryFilters()
            .Where(o => o.TenantId == tenantId
                && o.TableId == tableId
                && o.PaidAt == null
                && o.Status != OrderStatus.Paid
                && o.Status != OrderStatus.Cancelled);

    public async Task<IReadOnlyList<OrderStatusHistory>> GetStatusHistoryAsync(
        Guid orderId,
        CancellationToken cancellationToken = default)
        => await Context.OrderStatusHistories
            .AsNoTracking()
            .Where(h => h.OrderId == orderId)
            .OrderBy(h => h.ChangedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, DateTimeOffset>> GetLastStatusChangesAsync(
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken = default)
    {
        var ids = orderIds.ToArray();
        return await Context.OrderStatusHistories
            .AsNoTracking()
            .Where(h => ids.Contains(h.OrderId))
            .GroupBy(h => h.OrderId)
            .Select(g => new { g.Key, At = g.Max(h => h.ChangedAt) })
            .ToDictionaryAsync(x => x.Key, x => x.At, cancellationToken);
    }

    public async Task<IReadOnlyList<Order>> GetKitchenOrdersAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .Where(o => o.RestaurantId == restaurantId
                && (o.Status == OrderStatus.Pending
                    || o.Status == OrderStatus.Confirmed
                    || o.Status == OrderStatus.Preparing
                    || o.Status == OrderStatus.Ready))
            .OrderBy(o => o.CreatedAt)
            .ToListAsync(cancellationToken);
}
