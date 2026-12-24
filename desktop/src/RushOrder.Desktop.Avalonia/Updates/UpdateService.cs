using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RushOrder.Desktop.Avalonia.Updates;

/// <summary>Looks for a new version when the app starts, and again every
/// <see cref="UpdateOptions.CheckInterval"/> until one is downloaded, so a terminal that is never
/// closed still hears of it. It is installed only when <see cref="InstallAndRestart"/> is called,
/// which the shell does between shifts, or on a quiet kitchen screen through
/// <see cref="RequestInstallDuringShift"/>.</summary>
public sealed class UpdateService : BackgroundService
{
    private readonly IAppUpdater _updater;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly TimeProvider _time;
    private readonly TimeSpan _checkInterval;
    private readonly ILogger<UpdateService> _logger;
    private volatile string? _readyVersion;

    public bool IsReady => _readyVersion is not null;

    /// <summary>A screen found a quiet moment to install without ending the shift. The shell keeps
    /// the shift so the new version can reopen it, then calls <see cref="InstallAndRestart"/>.</summary>
    public event Action? InstallDuringShiftRequested;

    public UpdateService(
        IAppUpdater updater, IHostApplicationLifetime lifetime, TimeProvider time,
        IOptions<UpdateOptions> options, ILogger<UpdateService> logger)
    {
        _updater = updater;
        _lifetime = lifetime;
        _time = time;
        _checkInterval = options.Value.CheckInterval;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await FetchAsync(stoppingToken);
            while (!IsReady)
            {
                await Task.Delay(_checkInterval, _time, stoppingToken);
                await FetchAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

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

    public void RequestInstallDuringShift()
    {
        if (IsReady) InstallDuringShiftRequested?.Invoke();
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
