namespace RushOrder.API.RateLimiting;

public static class RateLimitPolicies
{
    /// <summary>Order creation by guests, counted per table.</summary>
    public const string TableSessionOrders = "table-session-orders";

    // Sign-up, sign-in and refresh for customers: anonymous and password-guessable,
    // so much tighter than the global limit.
    public const string CustomerAuth = "customer-auth";
}
