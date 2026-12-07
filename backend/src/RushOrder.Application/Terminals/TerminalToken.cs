using System.Security.Cryptography;

namespace RushOrder.Application.Terminals;

public static class TerminalToken
{
    /// <summary>The header a paired terminal sends its token in.</summary>
    public const string HeaderName = "X-Terminal-Token";

    // 48 random bytes: the token is the terminal's only credential and lives on the device for months.
    public static string Generate()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
