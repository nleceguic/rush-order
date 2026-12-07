namespace RushOrder.Application.Common.Interfaces;

/// <summary>
/// Counts failed PIN sign-ins per user and terminal and locks that pair out for a while once they
/// add up. Keyed by the requested user id whether or not it exists, so a lockout says nothing
/// about which users exist.
/// </summary>
public interface IPinAttemptTracker
{
    Task<bool> IsLockedOutAsync(Guid terminalId, Guid userId, CancellationToken cancellationToken = default);

    /// <returns>True when this failure locked the pair out.</returns>
    Task<bool> RecordFailureAsync(Guid terminalId, Guid userId, CancellationToken cancellationToken = default);

    Task ResetAsync(Guid terminalId, Guid userId, CancellationToken cancellationToken = default);
}
