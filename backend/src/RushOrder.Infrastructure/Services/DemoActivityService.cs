using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Infrastructure.Persistence;
using RushOrder.Infrastructure.Persistence.Seeders;
using RushOrder.Infrastructure.Settings;

namespace RushOrder.Infrastructure.Services;

/// <summary>
/// Runs <see cref="DemoActivity"/> every hour at half past, local time, so it never meets the
/// nightly reset, which runs on the hour. Registered only when the demo is enabled.
/// </summary>
public sealed class DemoActivityService : BackgroundService
{
    private const int RunAtMinute = 30;

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<DemoActivityService> _logger;
    private readonly TimeZoneInfo _zone;

    public DemoActivityService(
        IServiceScopeFactory scopes, IOptions<DemoOptions> options, TimeProvider time, ILogger<DemoActivityService> logger)
    {
        _scopes = scopes;
        _time = time;
        _logger = logger;
        _zone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);
    }

    /// <summary>The first half past the hour strictly after <paramref name="now"/>.</summary>
    public static DateTimeOffset NextRun(DateTimeOffset now)
    {
        var hour = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, now.Offset);
        var candidate = hour.AddMinutes(RunAtMinute);
        return candidate > now ? candidate : candidate.AddHours(1);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = _time.GetUtcNow();
            try
            {
                await Task.Delay(NextRun(now) - now, _time, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await using var scope = _scopes.CreateAsyncScope();
                var ctx = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                // A job has no request to say which tenant it serves; Row-Level Security needs one.
                var tenantId = await DatabaseSeeder.FindDemoTenantIdAsync(ctx, stoppingToken)
                    ?? throw new InvalidOperationException("The demo restaurant is not seeded.");
                scope.ServiceProvider.GetRequiredService<ICurrentTenantService>().BindTenant(tenantId);
                var at = _time.GetUtcNow();
                var outcome = await DemoActivity.RefreshAsync(ctx, at, TimeZoneInfo.ConvertTime(at, _zone).Hour, stoppingToken);
                _logger.LogInformation(
                    "Demo activity: closed {Closed} orders, freed {Freed} tables, placed {Placed}; {Active} active",
                    outcome.Closed, outcome.TablesFreed, outcome.Placed, outcome.ActiveAfter);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                // The next run tries again; a quiet hour in the demo is not worth more.
                _logger.LogError(ex, "Demo activity failed");
            }
        }
    }
}
