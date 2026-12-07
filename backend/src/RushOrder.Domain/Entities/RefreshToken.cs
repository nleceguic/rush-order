using System.Security.Cryptography;
using System.Text;
using RushOrder.Domain.Common;
using RushOrder.Domain.Enums;

namespace RushOrder.Domain.Entities;

public sealed class RefreshToken : BaseEntity
{
    // A staff user id or a customer id, depending on Subject.
    public Guid UserId { get; private set; }
    public TokenSubject Subject { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }
    public bool IsRevoked { get; private set; }
    public string? ReplacedByTokenHash { get; private set; }
    public string CreatedByIp { get; private set; } = string.Empty;
    public Guid FamilyId { get; private set; }

    public bool IsExpired => DateTimeOffset.UtcNow >= ExpiresAt;
    public bool IsActive => !IsRevoked && !IsExpired;

    private RefreshToken() { }

    private RefreshToken(Guid userId, string tokenHash, DateTimeOffset expiresAt, string createdByIp, Guid familyId, TokenSubject subject)
    {
        UserId = userId;
        Subject = subject;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        CreatedByIp = createdByIp;
        FamilyId = familyId;
    }

    public static RefreshToken Create(
        Guid userId,
        string tokenHash,
        DateTimeOffset expiresAt,
        string createdByIp,
        Guid? familyId = null,
        TokenSubject subject = TokenSubject.Staff)
        => new(userId, tokenHash, expiresAt, createdByIp, familyId ?? Guid.NewGuid(), subject);

    public static string HashToken(string rawToken)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))).ToLowerInvariant();

    public void Revoke(string? replacedByTokenHash = null)
    {
        IsRevoked = true;
        ReplacedByTokenHash = replacedByTokenHash;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
