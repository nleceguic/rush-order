using System.Collections.Concurrent;
using RushOrder.Infrastructure.Push;

namespace RushOrder.API.IntegrationTests.Infrastructure;

/// <summary>Records web pushes instead of calling a push service, and reports itself configured.</summary>
public sealed class CapturingWebPushSender : IWebPushSender
{
    private readonly ConcurrentQueue<(WebPushTarget Target, WebPushMessage Message)> _sent = new();

    public bool IsConfigured => true;

    public IReadOnlyList<(WebPushTarget Target, WebPushMessage Message)> Sent => _sent.ToList();

    public void Clear() => _sent.Clear();

    public Task SendAsync(WebPushTarget target, WebPushMessage message, CancellationToken cancellationToken = default)
    {
        _sent.Enqueue((target, message));
        return Task.CompletedTask;
    }
}
