using Microsoft.Extensions.Hosting;
using RushOrder.Desktop.Avalonia.Updates;

namespace RushOrder.Desktop.Avalonia.Tests.Support;

/// <summary>A release feed with <see cref="Available"/> in it, or one that cannot be reached.</summary>
public sealed class FakeUpdater : IAppUpdater
{
    public string? Available { get; set; }
    public bool IsUnreachable { get; set; }
    public bool CannotInstall { get; set; }
    public int Installs { get; private set; }
    public int Fetches { get; private set; }

    public Task<string?> FetchAsync(CancellationToken ct)
    {
        Fetches++;
        return IsUnreachable ? Task.FromException<string?>(new HttpRequestException("No network.")) : Task.FromResult(Available);
    }

    public void InstallWhenClosed()
    {
        if (CannotInstall) throw new InvalidOperationException("The updater is missing.");
        Installs++;
    }
}

public sealed class FakeLifetime : IHostApplicationLifetime
{
    public bool IsStopping { get; private set; }
    public CancellationToken ApplicationStarted => CancellationToken.None;
    public CancellationToken ApplicationStopping => CancellationToken.None;
    public CancellationToken ApplicationStopped => CancellationToken.None;
    public void StopApplication() => IsStopping = true;
}
