namespace RushOrder.Desktop.Core.Configuration;

public sealed class ConnectivityOptions
{
    public const string SectionName = "Connectivity";

    /// <summary>How often the API's liveness endpoint is probed while the app runs.</summary>
    public TimeSpan HealthCheckInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>A probe that takes longer than this counts as the API being unreachable.</summary>
    public TimeSpan HealthCheckTimeout { get; set; } = TimeSpan.FromSeconds(5);
}
