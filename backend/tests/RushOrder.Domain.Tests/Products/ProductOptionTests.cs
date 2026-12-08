using FluentAssertions;
using RushOrder.Domain.Entities;
using RushOrder.Domain.ValueObjects;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Domain.Tests.Products;

public sealed class ProductOptionTests
{
    private static readonly Guid HalfPortion = Guid.NewGuid();
    private static readonly Guid FullPortion = Guid.NewGuid();
    private static readonly Guid Rare = Guid.NewGuid();
    private static readonly Guid WellDone = Guid.NewGuid();
    private static readonly Guid Egg = Guid.NewGuid();
    private static readonly Guid Fries = Guid.NewGuid();
    private static readonly Guid Peppers = Guid.NewGuid();

    // Base 8,50 € · Ración: media +0 / entera +7 · Punto (optional) · Extras up to 2.
    private static Product BuildSteakLikeProduct(bool peppersAvailable = true)
    {
        var product = new ProductBuilder().WithPrice(new Money(8.50m, "EUR")).Build();
        product.SetOptionGroups(
        [
            new(null, "Ración", OptionSelection.Single, Required: true, MaxSelections: null,
            [
                new(HalfPortion, "Media ración", 0m),
                new(FullPortion, "Ración", 7.00m),
            ]),
            new(null, "Punto", OptionSelection.Single, Required: false, MaxSelections: null,
            [
                new(Rare, "Poco hecho", 0m),
                new(WellDone, "Hecho", 0m),
            ]),
            new(null, "Extras", OptionSelection.Multiple, Required: false, MaxSelections: 2,
            [
                new(Egg, "Huevo frito", 1.50m),
                new(Fries, "Patatas", 2.25m),
                new(Peppers, "Pimientos", 3.10m, IsAvailable: peppersAvailable),
            ]),
        ]);
        return product;
    }

    // ── PriceSelection ─────────────────────────────────────────────────────────

    public static TheoryData<Guid[], decimal> Combinations() => new()
    {
        { [HalfPortion], 8.50m },
        { [FullPortion], 15.50m },
        { [HalfPortion, Rare], 8.50m },
        { [FullPortion, WellDone, Egg], 17.00m },
        { [HalfPortion, Egg, Fries], 12.25m },
        { [FullPortion, Rare, Fries, Peppers], 20.85m },
        { [Peppers, Egg, FullPortion], 20.10m },
    };

    [Theory]
    [MemberData(nameof(Combinations))]
    public void PriceSelection_AddsEverySupplementToTheBasePrice(Guid[] picked, decimal expected)
    {
        var product = BuildSteakLikeProduct();

        var priced = product.PriceSelection(picked);

        priced.UnitPrice.Should().Be(new Money(expected, "EUR"));
    }

    [Fact]
    public void PriceSelection_LabelsEachPickWithItsGroupInMenuOrder()
    {
        var product = BuildSteakLikeProduct();

        var priced = product.PriceSelection([Fries, Rare, FullPortion]);

        priced.Modifiers.Should().Equal("Ración: Ración", "Punto: Poco hecho", "Extras: Patatas");
        priced.OptionIds.Should().Equal(FullPortion, Rare, Fries);
    }

    [Fact]
    public void PriceSelection_ProductWithoutOptions_ChargesTheBasePrice()
    {
        var product = new ProductBuilder().WithPrice(new Money(3.50m, "EUR")).Build();

        var priced = product.PriceSelection([]);

        priced.UnitPrice.Amount.Should().Be(3.50m);
        priced.Modifiers.Should().BeEmpty();
    }

    [Fact]
    public void PriceSelection_RequiredGroupLeftEmpty_Throws()
    {
        var act = () => BuildSteakLikeProduct().PriceSelection([Egg]);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Ración*");
    }

    [Fact]
    public void PriceSelection_TwoPicksInASingleChoiceGroup_Throws()
    {
        var act = () => BuildSteakLikeProduct().PriceSelection([HalfPortion, FullPortion]);

        act.Should().Throw<InvalidOperationException>().WithMessage("At most 1*");
    }

    [Fact]
    public void PriceSelection_MoreExtrasThanTheLimit_Throws()
    {
        var act = () => BuildSteakLikeProduct().PriceSelection([HalfPortion, Egg, Fries, Peppers]);

        act.Should().Throw<InvalidOperationException>().WithMessage("At most 2*");
    }

    [Fact]
    public void PriceSelection_OptionOfAnotherProduct_Throws()
    {
        var act = () => BuildSteakLikeProduct().PriceSelection([HalfPortion, Guid.NewGuid()]);

        act.Should().Throw<InvalidOperationException>().WithMessage("*does not belong*");
    }

    [Fact]
    public void PriceSelection_SameOptionTwice_Throws()
    {
        var act = () => BuildSteakLikeProduct().PriceSelection([HalfPortion, Egg, Egg]);

        act.Should().Throw<InvalidOperationException>().WithMessage("*twice*");
    }

    [Fact]
    public void PriceSelection_UnavailableOption_Throws()
    {
        var act = () => BuildSteakLikeProduct(peppersAvailable: false).PriceSelection([HalfPortion, Peppers]);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Pimientos*not available*");
    }

    // ── SetOptionGroups ────────────────────────────────────────────────────────

    [Fact]
    public void SetOptionGroups_KeepsGivenIdsAndCreatesMissingOnes()
    {
        var product = BuildSteakLikeProduct();

        product.OptionGroups[0].Options.Select(o => o.Id).Should().Equal(HalfPortion, FullPortion);
        product.OptionGroups.Should().OnlyContain(g => g.Id != Guid.Empty);
    }

    [Fact]
    public void SetOptionGroups_ReplacesThePreviousGroups()
    {
        var product = BuildSteakLikeProduct();

        product.SetOptionGroups([]);

        product.OptionGroups.Should().BeEmpty();
    }

    [Fact]
    public void SetOptionGroups_OptionIdUsedInTwoGroups_Throws()
    {
        var product = new ProductBuilder().Build();
        var shared = Guid.NewGuid();

        var act = () => product.SetOptionGroups(
        [
            new(null, "A", OptionSelection.Single, true, null, [new(shared, "Uno", 0m)]),
            new(null, "B", OptionSelection.Single, true, null, [new(shared, "Otro", 0m)]),
        ]);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(OptionSelection.Single, 1)]
    [InlineData(OptionSelection.Multiple, 0)]
    [InlineData(OptionSelection.Multiple, 3)]
    public void SetOptionGroups_InvalidSelectionLimit_Throws(OptionSelection selection, int max)
    {
        var product = new ProductBuilder().Build();

        var act = () => product.SetOptionGroups(
        [
            new(null, "Extras", selection, false, max, [new(null, "Uno", 0m), new(null, "Dos", 1m)]),
        ]);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0.125)]
    public void SetOptionGroups_InvalidSupplement_Throws(decimal supplement)
    {
        var product = new ProductBuilder().Build();

        var act = () => product.SetOptionGroups(
        [
            new(null, "Extras", OptionSelection.Multiple, false, null, [new(null, "Uno", supplement)]),
        ]);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void SetOptionGroups_GroupWithoutOptions_Throws()
    {
        var product = new ProductBuilder().Build();

        var act = () => product.SetOptionGroups([new(null, "Ración", OptionSelection.Single, true, null, [])]);

        act.Should().Throw<ArgumentException>();
    }
}
