using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace RushOrder.API.IntegrationTests.Infrastructure;

/// <summary>Every Serilog event the API writes, picked up through ReadFrom.Services.</summary>
public sealed class CapturingLogSink : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _events = new();

    public IReadOnlyList<LogEvent> Events => [.. _events];

    public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
}
