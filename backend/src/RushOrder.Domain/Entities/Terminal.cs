using System.Security.Cryptography;
using System.Text;
using RushOrder.Domain.Common;

namespace RushOrder.Domain.Entities;

/// <summary>
/// A shared device in a restaurant, paired once by an owner or manager. Its token lets the device
/// list the staff and sign them in by PIN, nothing else. Only the token's hash is stored.
/// </summary>
public sealed class Terminal : TenantEntity
{
    public const int MaxNameLength = 60;

    public Guid RestaurantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string TokenHash { get; private set; } = string.Empty;
    public Guid PairedByUserId { get; private set; }
    public DateTimeOffset? LastUsedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public Guid? RevokedByUserId { get; private set; }

    public bool IsRevoked => RevokedAt is not null;

    private Terminal() { } // EF Core

    private Terminal(Guid tenantId, Guid restaurantId, string name, string tokenHash, Guid pairedByUserId)
        : base(tenantId)
    {
        if (restaurantId == Guid.Empty)
            throw new ArgumentException("RestaurantId cannot be empty.", nameof(restaurantId));
        if (pairedByUserId == Guid.Empty)
            throw new ArgumentException("PairedByUserId cannot be empty.", nameof(pairedByUserId));
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        RestaurantId = restaurantId;
        Name = NormaliseName(name);
        TokenHash = tokenHash;
        PairedByUserId = pairedByUserId;
    }

    public static Terminal Pair(Guid tenantId, Guid restaurantId, string name, string tokenHash, Guid pairedByUserId)
        => new(tenantId, restaurantId, name, tokenHash, pairedByUserId);

    public static string HashToken(string rawToken)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))).ToLowerInvariant();

    public void Revoke(Guid revokedByUserId)
    {
        if (revokedByUserId == Guid.Empty)
            throw new ArgumentException("RevokedByUserId cannot be empty.", nameof(revokedByUserId));
        if (IsRevoked)
            throw new InvalidOperationException("The terminal is already revoked.");

        RevokedAt = DateTimeOffset.UtcNow;
        RevokedByUserId = revokedByUserId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Rename(string name)
    {
        if (IsRevoked) throw new InvalidOperationException("The terminal is revoked.");
        Name = NormaliseName(name);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void RecordUse()
    {
        LastUsedAt = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static string NormaliseName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        if (trimmed.Length > MaxNameLength)
            throw new ArgumentException($"Terminal name cannot exceed {MaxNameLength} characters.", nameof(name));
        return trimmed;
    }
}
