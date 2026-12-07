using System.Globalization;
using Microsoft.Extensions.Caching.Distributed;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals;

namespace RushOrder.Infrastructure.Services;

public sealed class RedisPinAttemptTracker : IPinAttemptTracker
{
    private readonly IDistributedCache _cache;

    public RedisPinAttemptTracker(IDistributedCache cache) => _cache = cache;

    public async Task<bool> IsLockedOutAsync(Guid terminalId, Guid userId, CancellationToken cancellationToken = default)
        => await _cache.GetStringAsync(LockKey(terminalId, userId), cancellationToken) is not null;

    public async Task<bool> RecordFailureAsync(Guid terminalId, Guid userId, CancellationToken cancellationToken = default)
    {
        var failuresKey = FailuresKey(terminalId, userId);
        var current = await _cache.GetStringAsync(failuresKey, cancellationToken);
        var failures = (current is null ? 0 : int.Parse(current, CultureInfo.InvariantCulture)) + 1;

        if (failures >= PinPolicy.MaxFailedAttempts)
        {
            await _cache.SetStringAsync(LockKey(terminalId, userId), "1",
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = PinPolicy.LockoutDuration },
                cancellationToken);
            await _cache.RemoveAsync(failuresKey, cancellationToken);
            return true;
        }

        // Failures spread over longer than a lockout no longer count towards one.
        await _cache.SetStringAsync(failuresKey, failures.ToString(CultureInfo.InvariantCulture),
            new DistributedCacheEntryOptions { SlidingExpiration = PinPolicy.LockoutDuration },
            cancellationToken);
        return false;
    }

    public Task ResetAsync(Guid terminalId, Guid userId, CancellationToken cancellationToken = default)
        => _cache.RemoveAsync(FailuresKey(terminalId, userId), cancellationToken);

    private static string FailuresKey(Guid terminalId, Guid userId) => $"pin:failures:{terminalId:N}:{userId:N}";
    private static string LockKey(Guid terminalId, Guid userId) => $"pin:lock:{terminalId:N}:{userId:N}";
}
