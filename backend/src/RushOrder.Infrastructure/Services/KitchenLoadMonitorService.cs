using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Hubs;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.Infrastructure.Services;

// Every 2 minutes, recomputes the ETA for every in-flight order (Confirmed /
// Preparing) — kitchen load changes as new orders come in and others finish,
// so an ETA set at order-creation time can go stale. Tells the guests at the
// order's table when the change is material (>= 2 min), so the tracking
// screen isn't redrawn for 30-second fluctuations.
public sealed class KitchenLoadMonitorService : BackgroundService
{
    public const string EstimateMethod = "OrderEstimateChanged";

    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);
    private const int MaterialChangeMinutes = 2;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHubContext<OrderTrackingHub> _trackingHub;
    private readonly ILogger<KitchenLoadMonitorService> _logger;

    public KitchenLoadMonitorService(
        IServiceScopeFactory scopeFactory, IHubContext<OrderTrackingHub> trackingHub, ILogger<KitchenLoadMonitorService> logger)
    {
        _scopeFactory = scopeFactory;
        _trackingHub = trackingHub;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RecomputeEtasAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during kitchen load monitor cycle");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }

    /// <summary>One pass over the in-flight orders of every tenant; the service runs it every two minutes.</summary>
    public Task RecomputeEtasAsync(CancellationToken ct) =>
        TenantRuns.ForEachTenantAsync(_scopeFactory, RecomputeEtasForTenantAsync, _logger, ct);

    private async Task RecomputeEtasForTenantAsync(IServiceProvider services, CancellationToken ct)
    {
        var context = services.GetRequiredService<AppDbContext>();
        var prepTimeService = services.GetRequiredService<IPrepTimeService>();

        var inFlightOrders = await context.Orders
            .IgnoreQueryFilters()
            .Where(o => o.Status == OrderStatus.Confirmed || o.Status == OrderStatus.Preparing)
            .ToListAsync(ct);

        if (inFlightOrders.Count == 0) return;

        var productIds = inFlightOrders.SelectMany(o => o.Items.Select(i => i.ProductId)).Distinct().ToList();
        var prepMinutesByProduct = await context.Products
            .IgnoreQueryFilters()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.PreparationMinutes, ct);

        foreach (var order in inFlightOrders)
        {
            try
            {
                var items = order.Items
                    .Select(i => new PrepTimeItem(
                        i.ProductId,
                        prepMinutesByProduct.GetValueOrDefault(i.ProductId, 10),
                        i.Quantity))
                    .ToList();

                var newEtaMinutes = await prepTimeService.GetEtaMinutesAsync(order.RestaurantId, items, ct);
                // Counted from when the order was placed, as the first estimate was: counted from
                // now, every pass would push the time forward and it would never arrive.
                var newEstimatedReadyAt = order.CreatedAt.AddMinutes(newEtaMinutes);

                var previous = order.EstimatedReadyAt;
                var changedMaterially = previous is null
                    || Math.Abs((newEstimatedReadyAt - previous.Value).TotalMinutes) >= MaterialChangeMinutes;

                if (!changedMaterially) continue;

                order.SetEstimatedReadyAt(newEstimatedReadyAt);
                await context.SaveChangesAsync(ct);

                await _trackingHub.Clients
                    .Groups(OrderTrackingHub.TableGroup(order.TableId), OrderTrackingHub.OrderGroup(order.Id))
                    .SendAsync(EstimateMethod, order.Id, newEstimatedReadyAt, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "ETA recompute failed for order {OrderId}", order.Id);
            }
        }
    }
}
