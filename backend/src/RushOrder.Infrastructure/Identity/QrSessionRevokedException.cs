using Microsoft.IdentityModel.Tokens;

namespace RushOrder.Infrastructure.Identity;

/// <summary>The table's QR code was regenerated after this session token was issued.</summary>
public sealed class QrSessionRevokedException : SecurityTokenException
{
    public QrSessionRevokedException() : base("The table session is no longer valid.") { }
}
