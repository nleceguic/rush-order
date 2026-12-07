using System.Text.RegularExpressions;
using FluentValidation;
using FluentValidation.Results;

namespace RushOrder.Application.Terminals;

public static partial class PinPolicy
{
    public const int MinLength = 4;
    public const int MaxLength = 6;
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

    private const string FormatMessage = "PIN must be 4 to 6 digits.";

    public static bool IsValid(string? pin) => pin is not null && PinFormat().IsMatch(pin);

    public static IRuleBuilderOptions<T, string> ValidPin<T>(this IRuleBuilder<T, string> rule)
        => rule.Must(IsValid).WithMessage(FormatMessage);

    /// <summary>
    /// Checked again where a PIN is stored, so a malformed PIN can never become a credential
    /// whatever runs, or does not run, before the handler.
    /// </summary>
    public static void EnsureValid(string pin)
    {
        if (!IsValid(pin))
            throw new ValidationException([new ValidationFailure("Pin", FormatMessage)]);
    }

    [GeneratedRegex("^[0-9]{4,6}$", RegexOptions.CultureInvariant)]
    private static partial Regex PinFormat();
}
