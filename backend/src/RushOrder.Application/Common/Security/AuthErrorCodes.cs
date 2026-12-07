namespace RushOrder.Application.Common.Security;

/// <summary>
/// Machine-readable reasons sent in the "code" field of a 401 or 429 body, so clients can react
/// without parsing messages. The PWA renews a table session on any of the 401 codes and asks the
/// guest to scan again only when renewal fails.
/// </summary>
public static class AuthErrorCodes
{
    public const string TokenMissing = "token_missing";
    public const string TokenExpired = "token_expired";
    public const string TokenInvalid = "token_invalid";
    public const string QrSessionRevoked = "qr_session_revoked";
    public const string RateLimited = "rate_limited";
}
