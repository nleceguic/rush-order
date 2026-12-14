using System.Globalization;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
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
/// Puts the public demo back as it was seeded every night at <see cref="DemoOptions.ResetTime"/>,
/// local time. If the API was down at that time, it resets as soon as it starts, so a morning
/// visitor never finds yesterday's orders. Registered only when the demo is enabled, after the
/// database initializer.
/// </summary>
public sealed class DemoResetService : BackgroundService
{
    internal const string LastResetKey = "demo:last-reset";
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly IDistributedCache _cache;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly DemoOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<DemoResetService> _logger;
    private readonly OwnerDatabase _owner;
    private readonly TimeOnly _resetAt;
    private readonly TimeZoneInfo _zone;

    public DemoResetService(
        IServiceScopeFactory scopes,
        IDistributedCache cache,
        IHostEnvironment environment,
        IConfiguration configuration,
        IOptions<DemoOptions> options,
        TimeProvider time,
        ILogger<DemoResetService> logger,
        OwnerDatabase owner)
    {
        _scopes = scopes;
        _cache = cache;
        _environment = environment;
        _configuration = configuration;
        _options = options.Value;
        _time = time;
        _logger = logger;
        _owner = owner;
        _resetAt = TimeOnly.ParseExact(_options.ResetTime, "HH:mm", CultureInfo.InvariantCulture);
        _zone = TimeZoneInfo.FindSystemTimeZoneById(_options.TimeZone);
    }

    /// <summary>The first reset time strictly after <paramref name="now"/>.</summary>
    public static DateTimeOffset NextReset(DateTimeOffset now, TimeOnly at, TimeZoneInfo zone)
    {
        var localDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var candidate = AtLocal(localDay, at, zone);
        return candidate > now ? candidate : AtLocal(localDay.AddDays(1), at, zone);
    }

    /// <summary>The last reset time at or before <paramref name="now"/>.</summary>
    public static DateTimeOffset PreviousReset(DateTimeOffset now, TimeOnly at, TimeZoneInfo zone)
    {
        var localDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var candidate = AtLocal(localDay, at, zone);
        return candidate <= now ? candidate : AtLocal(localDay.AddDays(-1), at, zone);
    }

    // A time skipped by a daylight saving change moves to the hour after it.
    private static DateTimeOffset AtLocal(DateOnly day, TimeOnly at, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(at, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Lets the host finish starting; the database initializer has already run.
        await Task.Yield();

        if (await IsOverdueAsync(stoppingToken))
        {
            _logger.LogInformation("The demo missed its last reset: resetting it now");
            await TryResetAsync(stoppingToken);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var now = _time.GetUtcNow();
            var next = NextReset(now, _resetAt, _zone);
            _logger.LogInformation("Next demo reset at {At:O}", next);

            try
            {
                await Task.Delay(next - now, _time, stoppingToken);
                while (!await TryResetAsync(stoppingToken))
                    await Task.Delay(RetryAfterFailure, _time, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    private async Task<bool> IsOverdueAsync(CancellationToken ct)
    {
        try
        {
            var stored = await _cache.GetStringAsync(LastResetKey, ct);
            var due = PreviousReset(_time.GetUtcNow(), _resetAt, _zone);
            return !DateTimeOffset.TryParse(stored, CultureInfo.InvariantCulture, DateTimeStyles.None, out var last) || last < due;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Without Redis there is no telling; the scheduled reset still runs.
            _logger.LogWarning(ex, "Could not read when the demo was last reset");
            return false;
        }
    }

    private async Task<bool> TryResetAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            // As the owner, like the seed it repeats: it deletes and writes the demo tenant's rows in
            // one transaction, including the tables Row-Level Security guards.
            await using var ctx = _owner.CreateContext(scope.ServiceProvider);
            var qrBaseUrl = scope.ServiceProvider.GetRequiredService<IQrCodeSettings>().BaseUrl;
            var seeder = new DatabaseSeeder(qrBaseUrl);

            var keep = new List<string> { _options.TerminalToken! };
            if (_environment.IsDevelopment()) keep.Add(DatabaseSeeder.DemoTerminalToken);

            var password = DatabaseInitializer.DemoStaffPassword(_environment, _configuration);
            await seeder.ResetDemoTenantAsync(ctx, password, keep, ct);
            await DatabaseSeeder.EnsurePublicDemoTerminalAsync(ctx, _options.TerminalToken!, ct);

            await _cache.SetStringAsync(LastResetKey, _time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture), ct);
            _logger.LogInformation("Demo reset complete");
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Demo reset failed; trying again in {Minutes} minutes", RetryAfterFailure.TotalMinutes);
            return false;
        }
    }
}
