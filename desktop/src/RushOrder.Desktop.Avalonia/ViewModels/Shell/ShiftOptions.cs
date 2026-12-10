namespace RushOrder.Desktop.Avalonia.ViewModels.Shell;

/// <summary>Bound from the <c>Shift</c> section.</summary>
public sealed class ShiftOptions
{
    public const string SectionName = "Shift";

    /// <summary>A shift with no touch, click or key press for this long is closed and the terminal
    /// goes back to the sign-in screen. Kitchen screens never close on their own.</summary>
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromMinutes(15);
}
