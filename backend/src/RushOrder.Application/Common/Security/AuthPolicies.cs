namespace RushOrder.Application.Common.Security;

public static class AuthPolicies
{
    /// <summary>A guest holding a table session token, or any staff member.</summary>
    public const string TableSessionOrStaff = "TableSessionOrStaff";
}
