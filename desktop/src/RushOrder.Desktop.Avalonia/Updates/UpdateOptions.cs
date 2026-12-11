namespace RushOrder.Desktop.Avalonia.Updates;

/// <summary>Bound from the <c>Updates</c> section.</summary>
public sealed class UpdateOptions
{
    public const string SectionName = "Updates";

    /// <summary>Where new versions are published: a GitHub repository, another web address or a
    /// folder. Empty turns updates off.</summary>
    public string? Source { get; set; }
}
