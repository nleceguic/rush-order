using Dapper;
using Microsoft.AspNetCore.SignalR;
using RushOrder.Infrastructure.Persistence;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RushOrder.Application.Analytics.DTOs;
using RushOrder.Infrastructure.Hubs;
using RushOrder.Infrastructure.Persistence.Repositories;

namespace RushOrder.Infrastructure.Services;

public sealed class AlertMonitoringService : BackgroundService
{
    private readonly IHubContext<RestaurantHub> _hub;
    private readonly DbConnectionFactory _connections;
    private readonly ILogger<AlertMonitoringService> _logger;
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    public AlertMonitoringService(
        IHubContext<RestaurantHub> hub,
        DbConnectionFactory connections,
        ILogger<AlertMonitoringService> logger)
    {
        _hub = hub;
        _connections = connections;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let the app fully start before running the first check
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunAlertsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during alert monitoring cycle");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }

    private async Task RunAlertsAsync(CancellationToken ct)
    {
        // Listing restaurants is cross-tenant (system connection); each restaurant's
        // alert queries then run on a connection bound to its own tenant.
        IEnumerable<(Guid RestaurantId, Guid TenantId)> restaurants;
        await using (var system = await _connections.OpenSystemConnectionAsync(ct))
        {
            const string restaurantsQuery = """
                SELECT "Id" AS RestaurantId, "TenantId"
                FROM restaurants
                WHERE "IsActive" = true
                """;

            restaurants = await system.QueryAsync<(Guid RestaurantId, Guid TenantId)>(
                new CommandDefinition(restaurantsQuery, cancellationToken: ct));
        }

        foreach (var (restaurantId, tenantId) in restaurants)
        {
            try
            {
                await using var conn = await _connections.OpenTenantConnectionAsync(tenantId, ct);
                var alerts = await AnalyticsRepository.GetActiveAlertsForRestaurantAsync(
                    conn, restaurantId, tenantId, ct);

                if (alerts.Count > 0)
                {
                    await _hub.Clients
                        .Group($"restaurant:{restaurantId}")
                        .SendAsync("AlertTriggered", alerts, ct);

                    _logger.LogDebug(
                        "Sent {Count} alert(s) to restaurant {RestaurantId}",
                        alerts.Count, restaurantId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Alert check failed for restaurant {RestaurantId}", restaurantId);
            }
        }
    }
}
