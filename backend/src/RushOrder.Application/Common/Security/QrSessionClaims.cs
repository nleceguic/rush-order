using System.Security.Cryptography;
using System.Text;

namespace RushOrder.Application.Common.Security;

/// <summary>
/// Claims carried by a table session token, the credential a guest receives when the PWA resolves
/// a table's QR code. The token identifies a table, never a person: no subject and no role.
/// </summary>
public static class QrSessionClaims
{
    public const string TokenUse = "token_use";
    public const string TokenUseValue = "qr_session";
    public const string TableId = "table_id";
    public const string RestaurantId = "restaurant_id";
    public const string QrFingerprint = "qr_fp";

    /// <summary>
    /// Ties a session to the QR code it was issued for. Regenerating a table's QR code changes the
    /// fingerprint, so every session issued for the previous code stops validating. The code itself
    /// stays out of the token because it is what lets anyone order at that table.
    /// </summary>
    public static string Fingerprint(string qrCode) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(qrCode)))[..16];
}
