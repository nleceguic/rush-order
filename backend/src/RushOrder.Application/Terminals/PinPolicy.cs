using System.Text.RegularExpressions;
using FluentValidation;

namespace RushOrder.Application.Terminals;

public static partial class PinPolicy
{
    public const int Length = 4;
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

    private const string FormatMessage = "PIN must be 4 digits.";

    public static bool IsValid(string? pin) => pin is not null && PinFormat().IsMatch(pin);

    public static IRuleBuilderOptions<T, string> ValidPin<T>(this IRuleBuilder<T, string> rule)
        => rule.Must(IsValid).WithMessage(FormatMessage);

    [GeneratedRegex("^[0-9]{4}$", RegexOptions.CultureInvariant)]
    private static partial Regex PinFormat();
}
