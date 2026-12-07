namespace RushOrder.Infrastructure.Identity;

// Customer tokens are validated by their own scheme and audience. The staff scheme
// rejects them, so a customer token grants nothing on endpoints that only check
// for an authenticated user.
public static class CustomerAuthentication
{
    public const string Scheme = "Customer";
    public const string Role = "Customer";

    // A guest at a table sends the table session token in Authorization, so a signed-in
    // customer's token travels in this header to be recognised on the same request.
    public const string TokenHeader = "X-Customer-Token";
}
