using RushOrder.Domain.Enums;
using RushOrder.Domain.ValueObjects;

namespace RushOrder.Domain.Loyalty;

// The customer app shows these same limits before the order is sent; the server
// applies them again because it is the only side that can be trusted.
public static class LoyaltyPolicy
{
    public const int PointsPerEuro = 100;

    // Points may cover at most this share of the order, VAT included.
    public const decimal MaxDiscountShare = 0.20m;

    public static int MaxRedeemablePoints(Money subtotal, int balance)
    {
        ArgumentNullException.ThrowIfNull(subtotal);
        var byPolicy = (int)Math.Floor(subtotal.Amount * MaxDiscountShare * PointsPerEuro);
        return Math.Max(0, Math.Min(balance, byPolicy));
    }

    public static Money DiscountFor(int points, string currency)
    {
        if (points < 0) throw new ArgumentException("Points cannot be negative.", nameof(points));
        return new Money((decimal)points / PointsPerEuro, currency);
    }

    // Minimum balance for each level, from the lowest.
    public static readonly IReadOnlyList<(LoyaltyLevel Level, int MinPoints)> Levels =
    [
        (LoyaltyLevel.Bronze, 0),
        (LoyaltyLevel.Silver, 500),
        (LoyaltyLevel.Gold, 2000),
        (LoyaltyLevel.Platinum, 5000),
    ];

    public static LoyaltyLevel LevelFor(int points)
        => Levels.Last(l => points >= l.MinPoints).Level;

    // Null at the top level.
    public static int? NextLevelThreshold(int points)
        => Levels.Where(l => l.MinPoints > points).Select(l => (int?)l.MinPoints).FirstOrDefault();
}
