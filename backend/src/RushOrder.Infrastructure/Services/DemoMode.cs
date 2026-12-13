using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Infrastructure.Settings;

namespace RushOrder.Infrastructure.Services;

/// <summary>Singleton: the database initializer records the demo tenant once it is seeded.</summary>
public sealed class DemoMode : IDemoMode
{
    private readonly DemoOptions _options;
    // Written once at start-up and read by every request: a reference swaps atomically, a Guid? does not.
    private volatile StrongBox<Guid>? _tenantId;

    public DemoMode(IOptions<DemoOptions> options) => _options = options.Value;

    public bool Enabled => _options.Enabled;

    public Guid? TenantId => _tenantId?.Value;

    public string ResetTime => _options.ResetTime;

    public string TimeZone => _options.TimeZone;

    internal void SetTenant(Guid tenantId) => _tenantId = new StrongBox<Guid>(tenantId);
}
