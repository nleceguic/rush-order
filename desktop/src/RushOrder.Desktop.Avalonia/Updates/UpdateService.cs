using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace RushOrder.Desktop.Avalonia.Updates;

/// <summary>Looks for a new version when the app starts and downloads it in the background. It is
/// installed only when <see cref="InstallAndRestart"/> is called, which the shell does between shifts.</summary>
public sealed class UpdateService : BackgroundService
{
    private readonly IAppUpdater _updater;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger<UpdateService> _logger;
    private volatile string? _readyVersion;

    public bool IsReady => _readyVersion is not null;

    public UpdateService(IAppUpdater updater, IHostApplicationLifetime lifetime, ILogger<UpdateService> logger)
    {
        _updater = updater;
        _lifetime = lifetime;
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => FetchAsync(stoppingToken);

    internal async Task FetchAsync(CancellationToken ct)
    {
        try
        {
            _readyVersion = await _updater.FetchAsync(ct);
            if (_readyVersion is { } version)
                _logger.LogInformation("Version {Version} is ready and will be installed when the shift ends", version);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            // No network, or a broken release: the restaurant carries on with the version it has.
            _logger.LogWarning(ex, "Could not check for updates");
        }
    }

    /// <summary>Closes the app so that the downloaded version replaces it. False if it could not.</summary>
    public bool InstallAndRestart()
    {
        if (!IsReady) return false;
        try
        {
            _updater.InstallWhenClosed();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Version {Version} could not be installed", _readyVersion);
            return false;
        }
        _logger.LogInformation("Closing to install version {Version}", _readyVersion);
        _lifetime.StopApplication();
        return true;
    }
}
