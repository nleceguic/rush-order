using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Core.Configuration;
using RushOrder.Desktop.Core.Http;

namespace RushOrder.Desktop.Core.Connectivity;

/// <summary>Probes the API's liveness endpoint on a fixed interval, so the app notices the API
/// going away (or coming back) even while no screen is making requests.</summary>
public sealed class ApiHealthMonitor : BackgroundService
{
    public const string HttpClientName = "api-health";
    private const string LivenessPath = "health/ready";

    private readonly IHttpClientFactory _httpClients;
    private readonly ConnectivityService _connectivity;
    private readonly ConnectivityOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<ApiHealthMonitor> _logger;

    public ApiHealthMonitor(
        IHttpClientFactory httpClients, ConnectivityService connectivity, IOptions<ConnectivityOptions> options,
        TimeProvider time, ILogger<ApiHealthMonitor> logger)
    {
        _httpClients = httpClients;
        _connectivity = connectivity;
        _options = options.Value;
        _time = time;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_options.HealthCheckInterval, _time);
        do
        {
            await ProbeAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task ProbeAsync(CancellationToken ct)
    {
        using var http = _httpClients.CreateClient(HttpClientName);
        try
        {
            using var response = await http.GetAsync(LivenessPath, ct);
            if (response.IsSuccessStatusCode)
            {
                _connectivity.ReportApiReachable(synced: false);
            }
            else
            {
                _logger.LogWarning("The API liveness probe answered {Status}", (int)response.StatusCode);
                _connectivity.ReportApiUnreachable();
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ApiErrors.IsUnreachable(ex))
        {
            _logger.LogDebug("The API liveness probe failed: {Reason}", ex.Message);
            _connectivity.ReportApiUnreachable();
        }
    }
}
