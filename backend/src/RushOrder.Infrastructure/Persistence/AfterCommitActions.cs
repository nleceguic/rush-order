using Microsoft.Extensions.Logging;

namespace RushOrder.Infrastructure.Persistence;

/// <summary>
/// Work that must only happen once the current unit of work is committed, such as telling
/// SignalR clients about a change. Domain events are handled before the save, so a client
/// notified from there could read the database before the change is visible, or be told about
/// a change that is then rolled back.
/// </summary>
public sealed class AfterCommitActions
{
    private readonly List<Func<Task>> _actions = [];
    private readonly ILogger<AfterCommitActions> _logger;

    public AfterCommitActions(ILogger<AfterCommitActions> logger) => _logger = logger;

    /// <summary>
    /// Queues an action. It gets no request cancellation token on purpose: the change is already
    /// committed, and the caller hanging up must not keep everyone else from hearing about it.
    /// </summary>
    public void Enqueue(Func<Task> action) => _actions.Add(action);

    public void Clear() => _actions.Clear();

    /// <summary>Runs and drops the queued actions. A failing action is logged and never undoes the commit.</summary>
    public async Task RunAsync()
    {
        var pending = _actions.ToList();
        _actions.Clear();

        foreach (var action in pending)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An action queued to run after commit failed.");
            }
        }
    }
}
