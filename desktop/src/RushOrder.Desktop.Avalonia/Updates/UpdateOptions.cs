namespace RushOrder.Desktop.Avalonia.Updates;

/// <summary>Bound from the <c>Updates</c> section.</summary>
public sealed class UpdateOptions
{
    public const string SectionName = "Updates";

    /// <summary>Where new versions are published: a GitHub repository, another web address or a
    /// folder. Empty turns updates off.</summary>
    public string? Source { get; set; }

    /// <summary>How long a running terminal waits before looking again. GitHub allows sixty
    /// unauthenticated calls an hour per address, shared by every terminal of the restaurant.</summary>
    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromHours(1);
}
