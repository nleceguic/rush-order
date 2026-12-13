namespace RushOrder.API.RateLimiting;

public static class RateLimitPolicies
{
    /// <summary>Order creation by guests, counted per table.</summary>
    public const string TableSessionOrders = "table-session-orders";

    // Sign-up, sign-in and refresh for customers: anonymous and password-guessable,
    // so much tighter than the global limit.
    public const string CustomerAuth = "customer-auth";

    // Sign-in with a password and its second step, and password reset, for staff: the same
    // guessing as a customer's sign-in, against accounts that can run the whole restaurant.
    public const string StaffAuth = "staff-auth";
    // Staff list and PIN sign-in from terminals. Per-user lockouts stop guessing one PIN; this
    // stops one address from walking through every user.
    public const string TerminalAuth = "terminal-auth";

    // Self-serve sign-up of a restaurant. Anonymous, it creates a tenant that stays, hashes a
    // password and may send an email, so one address gets a handful an hour.
    public const string Onboarding = "onboarding";
}
