using RushOrder.Domain.Common;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Loyalty;
using RushOrder.Domain.ValueObjects;

namespace RushOrder.Domain.Entities;

public sealed class Customer : TenantEntity
{
    public Email? Email { get; private set; }
    public string? Phone { get; private set; }
    public string? FirstName { get; private set; }
    public string? LastName { get; private set; }
    public string DeviceFingerprint { get; private set; } = string.Empty;
    public int LoyaltyPoints { get; private set; }
    public LoyaltyLevel LoyaltyLevel { get; private set; } = LoyaltyLevel.Bronze;
    public CustomerPreferences Preferences { get; private set; } = CustomerPreferences.Default;
    public Money TotalSpent { get; private set; } = Money.Zero("EUR");
    public string? PasswordHash { get; private set; }

    public bool HasAccount => PasswordHash is not null;

    public string DisplayName => FirstName is not null
        ? $"{FirstName} {LastName}".Trim()
        : Email?.Value ?? Phone ?? "Guest";

    private Customer() { } // EF Core

    private Customer(Guid tenantId, string deviceFingerprint, string currency) : base(tenantId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceFingerprint);
        DeviceFingerprint = deviceFingerprint;
        TotalSpent = Money.Zero(currency);
    }

    public static Customer Create(Guid tenantId, string deviceFingerprint, string currency = "EUR")
        => new(tenantId, deviceFingerprint, currency);

    // Turns a device-only customer into an account the customer can sign in to
    // from any device. Points and spend gathered on this device stay with it.
    public void OpenAccount(string email, string fullName, string passwordHash)
    {
        if (HasAccount) throw new InvalidOperationException("This customer already has an account.");
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        var name = fullName.Trim();
        var space = name.IndexOf(' ');
        FirstName = space < 0 ? name : name[..space];
        LastName = space < 0 ? null : name[(space + 1)..].Trim();
        Email = new Email(email);
        PasswordHash = passwordHash;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void UpdateProfile(string? firstName, string? lastName, string? email, string? phone)
    {
        FirstName = firstName?.Trim();
        LastName = lastName?.Trim();
        Email = email is not null ? new Email(email) : null;
        Phone = phone?.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void AddLoyaltyPoints(int points)
    {
        if (points <= 0) throw new ArgumentException("Points must be positive.", nameof(points));
        LoyaltyPoints += points;
        UpdateLoyaltyLevel();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void RedeemPoints(int points)
    {
        if (points <= 0) throw new ArgumentException("Points must be positive.", nameof(points));
        if (points > LoyaltyPoints)
            throw new InvalidOperationException($"Insufficient loyalty points. Available: {LoyaltyPoints}, requested: {points}.");
        LoyaltyPoints -= points;
        UpdateLoyaltyLevel();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void AddSpend(Money amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        TotalSpent += amount;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void UpdatePreferences(CustomerPreferences preferences)
    {
        Preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void AssociateDevice(string fingerprint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fingerprint);
        DeviceFingerprint = fingerprint;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    private void UpdateLoyaltyLevel() => LoyaltyLevel = LoyaltyPolicy.LevelFor(LoyaltyPoints);
}
