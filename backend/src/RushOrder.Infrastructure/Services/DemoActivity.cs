using Microsoft.EntityFrameworkCore;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;
using RushOrder.Infrastructure.Persistence.Seeders;

namespace RushOrder.Infrastructure.Services;

/// <summary>
/// Keeps the public demo looking like a service in progress at any hour. Between nightly resets
/// nobody cooks the seeded orders, so by the afternoon every one of them reads hours late. Each
/// run closes what has been open for more than an hour, as if it had been served and paid, frees
/// the tables left with nothing open, and places a few orders a few minutes old in different
/// states. It never leaves the demo without active orders and never takes them past
/// <see cref="MaxActiveOrders"/>, however often it runs.
/// </summary>
public static class DemoActivity
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(1);
    public const int MaxActiveOrders = 8;

    private static readonly OrderStatus[] OpenStatuses =
        [OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Served];

    // Dishes without options, so an order needs no choices; the guest count and the dishes vary by run.
    private static readonly string[][] Rounds =
    [
        ["Pan con tomate", "Gazpacho andaluz"],
        ["Paella valenciana", "Agua mineral (50cl)"],
        ["Tabla de ibéricos", "Zumo natural del día"],
        ["Crema catalana"],
    ];

    // The newest order is waiting for the kitchen, the next one is cooking and the oldest is ready.
    private static readonly (OrderStatus Status, int PlacedMinutesAgo)[] Fresh =
        [(OrderStatus.Pending, 3), (OrderStatus.Preparing, 12), (OrderStatus.Ready, 21)];

    public sealed record Outcome(int Closed, int TablesFreed, int Placed, int ActiveAfter);

    /// <param name="run">Which run this is (the local hour, say): it picks two or three orders and their dishes.</param>
    public static async Task<Outcome> RefreshAsync(AppDbContext ctx, DateTimeOffset now, int run, CancellationToken ct)
    {
        var tenantId = await DatabaseSeeder.FindDemoTenantIdAsync(ctx, ct)
            ?? throw new InvalidOperationException("The demo restaurant is not seeded.");
        var restaurant = await ctx.Restaurants.IgnoreQueryFilters().FirstAsync(r => r.TenantId == tenantId, ct);
        var staleBefore = now - StaleAfter;

        var closed = await CloseStaleOrdersAsync(ctx, tenantId, now, ct);
        var freed = await FreeIdleTablesAsync(ctx, tenantId, staleBefore, ct);

        var active = await ctx.Orders.IgnoreQueryFilters()
            .CountAsync(o => o.TenantId == tenantId && OpenStatuses.Contains(o.Status), ct);
        var wanted = Math.Min(run % 2 == 0 ? 3 : 2, MaxActiveOrders - active);
        var placed = wanted > 0 ? await PlaceAsync(ctx, tenantId, restaurant.Id, now, run, wanted, ct) : 0;

        return new Outcome(closed, freed, placed, active + placed);
    }

    private static async Task<int> CloseStaleOrdersAsync(AppDbContext ctx, Guid tenantId, DateTimeOffset now, CancellationToken ct)
    {
        var staleBefore = now - StaleAfter;
        var stale = await ctx.Orders.IgnoreQueryFilters()
            .Where(o => o.TenantId == tenantId && OpenStatuses.Contains(o.Status) && o.CreatedAt < staleBefore)
            .ToListAsync(ct);
        var staleIds = stale.Select(o => o.Id).ToList();
        var earlier = await ctx.OrderStatusHistories.IgnoreQueryFilters()
            .Where(h => staleIds.Contains(h.OrderId))
            .Select(h => new { h.Id, h.OrderId, h.ChangedAt })
            .ToListAsync(ct);

        foreach (var order in stale)
        {
            if (order.Status == OrderStatus.Pending) order.Confirm();
            if (order.Status == OrderStatus.Confirmed) order.StartPreparation();
            if (order.Status == OrderStatus.Preparing) order.MarkReady();
            if (order.Status == OrderStatus.Ready) order.MarkServed();
            if (!order.IsPaid) order.Pay();
        }

        var requests = await ctx.TableServiceRequests.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && r.Status != TableServiceRequestStatus.Resolved && r.CreatedAt < staleBefore)
            .ToListAsync(ct);
        foreach (var request in requests) request.Resolve(staffUserId: null);

        await ctx.SaveChangesAsync(ct);

        // The steps above are recorded now, an hour or more after each order was placed, and the
        // kitchen average counts from placed to ready: left as they are, the demo reports an hour
        // in the kitchen. Date each step as a normal service would have.
        var earlierIds = earlier.Select(h => h.Id).ToHashSet();
        var lastKnown = earlier.GroupBy(h => h.OrderId).ToDictionary(g => g.Key, g => g.Max(h => h.ChangedAt));
        var recorded = await ctx.OrderStatusHistories.IgnoreQueryFilters()
            .Where(h => staleIds.Contains(h.OrderId))
            .ToListAsync(ct);
        foreach (var order in stale)
        {
            var after = lastKnown.GetValueOrDefault(order.Id, order.CreatedAt);
            var steps = recorded.Where(h => h.OrderId == order.Id && !earlierIds.Contains(h.Id))
                .OrderBy(h => Array.IndexOf(ClosingSteps, h.ToStatus));
            foreach (var step in steps)
            {
                var at = order.CreatedAt + TypicalOffset(step.ToStatus, order.Id);
                if (at < after) at = after;
                if (at > now) at = now;
                await ctx.OrderStatusHistories.IgnoreQueryFilters().Where(h => h.Id == step.Id)
                    .ExecuteUpdateAsync(h => h.SetProperty(x => x.ChangedAt, at), ct);
                after = at;
            }
        }
        return stale.Count;
    }

    private static readonly OrderStatus[] ClosingSteps =
        [OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Served, OrderStatus.Paid];

    // Ready 10 to 16 minutes after being placed, under the kitchen's default 18-minute limit.
    private static TimeSpan TypicalOffset(OrderStatus step, Guid orderId)
    {
        var kitchen = 10 + (int)((uint)orderId.GetHashCode() % 7);
        return TimeSpan.FromMinutes(step switch
        {
            OrderStatus.Confirmed => 1,
            OrderStatus.Preparing => 2,
            OrderStatus.Ready => kitchen,
            OrderStatus.Served => kitchen + 3,
            _ => kitchen + 25,
        });
    }

    // A table seated for over an hour with nothing open, or left for cleaning, is free again.
    private static async Task<int> FreeIdleTablesAsync(AppDbContext ctx, Guid tenantId, DateTimeOffset staleBefore, CancellationToken ct)
    {
        var busy = await ctx.Orders.IgnoreQueryFilters()
            .Where(o => o.TenantId == tenantId && OpenStatuses.Contains(o.Status))
            .Select(o => o.TableId)
            .Distinct()
            .ToListAsync(ct);
        var idle = await ctx.Tables.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId && !busy.Contains(t.Id)
                && (t.Status == TableStatus.Cleaning || (t.Status == TableStatus.Occupied && t.OccupiedSince < staleBefore)))
            .ToListAsync(ct);

        foreach (var table in idle) table.MarkFree();
        await ctx.SaveChangesAsync(ct);
        return idle.Count;
    }

    private static async Task<int> PlaceAsync(
        AppDbContext ctx, Guid tenantId, Guid restaurantId, DateTimeOffset now, int run, int count, CancellationToken ct)
    {
        var tables = await ctx.Tables.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId && t.Status == TableStatus.Free)
            .OrderBy(t => t.Name)
            .ToListAsync(ct);
        var products = (await ctx.Products.IgnoreQueryFilters()
                .Where(p => p.TenantId == tenantId && p.IsAvailable)
                .ToListAsync(ct))
            .Where(p => p.OptionGroups.Count == 0)
            .ToDictionary(p => p.Name);
        var waiterId = await ctx.Users.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.Role == UserRole.Waiter)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);
        var yearStart = new DateTimeOffset(DateTimeOffset.UtcNow.Year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var sequence = await ctx.Orders.IgnoreQueryFilters()
            .CountAsync(o => o.RestaurantId == restaurantId && o.CreatedAt >= yearStart, ct);

        var placed = new List<(Order Order, Table Table, DateTimeOffset At)>();
        for (var i = 0; i < count && tables.Count > 0; i++)
        {
            // Spread over the floor rather than always filling the first free tables.
            var table = tables[(run * 5 + i * 3) % tables.Count];
            tables.Remove(table);

            var dishes = Rounds[(run + i) % Rounds.Length].Where(products.ContainsKey).Select(n => products[n]).ToList();
            if (dishes.Count == 0) continue;

            table.Open(2 + (run + i) % 3, waiterId);
            var source = i % 2 == 0 ? OrderSource.QR : OrderSource.Manual;
            var order = Order.Create(tenantId, restaurantId, table.Id, ++sequence, source, 0.10m, "EUR", waiterId: waiterId);
            foreach (var dish in dishes) order.AddItem(dish.Id, dish.Name, dish.Price, 1 + i % 2);

            var (status, minutesAgo) = Fresh[i];
            if (status != OrderStatus.Pending) { order.Confirm(); order.StartPreparation(); }
            if (status == OrderStatus.Ready) order.MarkReady();

            ctx.Orders.Add(order);
            placed.Add((order, table, now.AddMinutes(-minutesAgo)));
        }
        await ctx.SaveChangesAsync(ct);

        // Saved in one go, they would all look placed in the same instant: give each its own times.
        foreach (var (order, table, at) in placed)
        {
            await ctx.Orders.IgnoreQueryFilters().Where(o => o.Id == order.Id)
                .ExecuteUpdateAsync(o => o.SetProperty(x => x.CreatedAt, at), ct);
            await ctx.Tables.IgnoreQueryFilters().Where(t => t.Id == table.Id)
                .ExecuteUpdateAsync(t => t.SetProperty(x => x.OccupiedSince, at.AddMinutes(-2)), ct);
            (OrderStatus Status, DateTimeOffset At)[] steps =
                [(OrderStatus.Pending, at), (OrderStatus.Confirmed, at.AddMinutes(1)), (OrderStatus.Preparing, at.AddMinutes(2)),
                 (OrderStatus.Ready, at.AddMinutes(15))];
            foreach (var (step, stepAt) in steps)
                await ctx.OrderStatusHistories.IgnoreQueryFilters()
                    .Where(h => h.OrderId == order.Id && h.ToStatus == step)
                    .ExecuteUpdateAsync(h => h.SetProperty(x => x.ChangedAt, stepAt), ct);
        }
        return placed.Count;
    }
}
