using FluentAssertions;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Loyalty;
using RushOrder.Domain.ValueObjects;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Domain.Tests.Loyalty;

public sealed class LoyaltyTests
{
    [Theory]
    [InlineData(15.00, 1000, 300)] // 20 % of 15 EUR = 3 EUR = 300 points
    [InlineData(15.00, 120, 120)]  // the balance is the limit
    [InlineData(0.04, 1000, 0)]    // 0.8 cents rounds down to nothing
    [InlineData(15.00, 0, 0)]
    public void MaxRedeemablePoints_IsTheLowerOfBalanceAndPolicyCap(double subtotal, int balance, int expected)
        => LoyaltyPolicy.MaxRedeemablePoints(new Money((decimal)subtotal, "EUR"), balance).Should().Be(expected);

    [Theory]
    [InlineData(0, LoyaltyLevel.Bronze, 500)]
    [InlineData(499, LoyaltyLevel.Bronze, 500)]
    [InlineData(500, LoyaltyLevel.Silver, 2000)]
    [InlineData(2000, LoyaltyLevel.Gold, 5000)]
    [InlineData(5000, LoyaltyLevel.Platinum, null)]
    public void Levels_FollowThePointsBalance(int points, LoyaltyLevel level, int? next)
    {
        LoyaltyPolicy.LevelFor(points).Should().Be(level);
        LoyaltyPolicy.NextLevelThreshold(points).Should().Be(next);
    }

    [Fact]
    public void RedeemPoints_DiscountsTheOrderAndRecordsThePoints()
    {
        var order = new OrderBuilder().WithCustomer(Guid.NewGuid())
            .WithItem(price: new Money(1.50m, "EUR"), qty: 10).Build();

        order.RedeemPoints(200, customerBalance: 1000);

        order.RedeemedPoints.Should().Be(200);
        order.DiscountAmount.Amount.Should().Be(2.00m);
        order.Total.Amount.Should().Be(13.00m);
    }

    [Fact]
    public void RedeemPoints_AboveTheCap_Throws()
    {
        var order = new OrderBuilder().WithCustomer(Guid.NewGuid())
            .WithItem(price: new Money(1.50m, "EUR"), qty: 10).Build();

        var act = () => order.RedeemPoints(301, customerBalance: 1000);

        act.Should().Throw<InvalidOperationException>();
        order.RedeemedPoints.Should().Be(0);
    }

    [Fact]
    public void RedeemPoints_OnAGuestOrder_Throws()
    {
        var order = new OrderBuilder().WithItem(price: new Money(10m, "EUR")).Build();

        var act = () => order.RedeemPoints(100, customerBalance: 1000);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void RedeemPoints_Twice_Throws()
    {
        var order = new OrderBuilder().WithCustomer(Guid.NewGuid())
            .WithItem(price: new Money(50m, "EUR")).Build();
        order.RedeemPoints(100, customerBalance: 1000);

        var act = () => order.RedeemPoints(100, customerBalance: 900);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void OpenAccount_SplitsTheNameAndKeepsTheDevicePoints()
    {
        var customer = Customer.Create(Guid.NewGuid(), "device-1");
        customer.AddLoyaltyPoints(600);

        customer.OpenAccount("Ana@Example.com", "  Ana María López ", "hash");

        customer.HasAccount.Should().BeTrue();
        customer.FirstName.Should().Be("Ana");
        customer.LastName.Should().Be("María López");
        customer.Email!.Value.Should().Be("ana@example.com");
        customer.LoyaltyPoints.Should().Be(600);
        customer.LoyaltyLevel.Should().Be(LoyaltyLevel.Silver);
    }

    [Fact]
    public void OpenAccount_Twice_Throws()
    {
        var customer = Customer.Create(Guid.NewGuid(), "device-1");
        customer.OpenAccount("ana@example.com", "Ana", "hash");

        var act = () => customer.OpenAccount("otra@example.com", "Otra", "hash");

        act.Should().Throw<InvalidOperationException>();
    }
}
