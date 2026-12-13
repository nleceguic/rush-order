using Microsoft.Extensions.Options;

namespace RushOrder.Infrastructure.Settings;

/// <summary>
/// The public demo. When enabled, the demo restaurant is seeded and reset every night, its
/// terminal answers to <see cref="TerminalToken"/>, payments only accept Stripe test keys and its
/// staff and guests get tighter rate limits.
/// </summary>
public sealed class DemoOptions
{
    public const string Section = "Demo";

    // The token is published inside the desktop installers, but guessing it must still be out of reach.
    public const int MinTerminalTokenLength = 32;

    public bool Enabled { get; set; }

    /// <summary>
    /// Token of the demo terminal. The published desktop installers carry it, so it survives the
    /// nightly reset; changing it revokes the previous one on the next start.
    /// </summary>
    public string? TerminalToken { get; set; }

    public string ResetTime { get; set; } = "04:00";

    public string TimeZone { get; set; } = "Europe/Madrid";

    public bool IsValid(out string? error)
    {
        error = null;
        if (!Enabled) return true;

        if (string.IsNullOrWhiteSpace(TerminalToken) || TerminalToken.Length < MinTerminalTokenLength)
            error = $"Demo:TerminalToken needs at least {MinTerminalTokenLength} characters when Demo:Enabled is on.";
        else if (!TimeOnly.TryParseExact(ResetTime, "HH:mm", out _))
            error = "Demo:ResetTime must be a time such as 04:00.";
        else if (!TimeZoneInfo.TryFindSystemTimeZoneById(TimeZone, out _))
            error = $"Demo:TimeZone {TimeZone} is not a time zone this system knows.";

        return error is null;
    }
}

public sealed class DemoOptionsValidator : IValidateOptions<DemoOptions>
{
    public ValidateOptionsResult Validate(string? name, DemoOptions options) =>
        options.IsValid(out var error) ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(error!);
}
