namespace RushOrder.Application.Common.Interfaces;

/// <summary>
/// Whether this deployment is a public demo, and which tenant is the demo restaurant. The tenant
/// is known only once the database has been seeded; until then <see cref="TenantId"/> is null.
/// </summary>
public interface IDemoMode
{
    bool Enabled { get; }

    Guid? TenantId { get; }

    /// <summary>Local time of the nightly reset, as HH:mm.</summary>
    string ResetTime { get; }

    /// <summary>IANA time zone <see cref="ResetTime"/> is read in.</summary>
    string TimeZone { get; }
}
