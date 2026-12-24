namespace RushOrder.Application.Common.Security;

/// <summary>Claims of a staff access token beyond the registered JWT ones.</summary>
public static class StaffClaims
{
    /// <summary>The paired terminal a PIN sign-in came from. Absent after a password sign-in.</summary>
    public const string TerminalId = "terminal_id";
}
