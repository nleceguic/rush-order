namespace RushOrder.API.Common;

public static class RateLimitPolicies
{
    // Sign-up, sign-in and refresh for customers: anonymous and password-guessable,
    // so much tighter than the global limit.
    public const string CustomerAuth = "customer-auth";
}
