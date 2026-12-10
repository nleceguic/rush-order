using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests;

public sealed class AppHostShutdownTests
{
    [Fact]
    public async Task Shutdown_finishes_on_a_thread_whose_UI_loop_has_ended()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddHostedService<AwaitsWhileStopping>();
        using var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);

        var shutdown = Task.Factory.StartNew(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new EndedUiLoopContext());
            AppHost.Shutdown(host, TimeSpan.FromSeconds(5));
        }, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        var finished = await Task.WhenAny(shutdown, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Same(shutdown, finished);
        await shutdown;
    }

    /// <summary>Like a hub disconnecting: the stop resumes after an await.</summary>
    private sealed class AwaitsWhileStopping : IHostedService
    {
        public Task StartAsync(CancellationToken ct) => Task.CompletedTask;

        public async Task StopAsync(CancellationToken ct) => await Task.Delay(50, CancellationToken.None);
    }

    /// <summary>What the main thread keeps after the Avalonia loop returns: a context whose
    /// queued work never runs.</summary>
    private sealed class EndedUiLoopContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }
}
