using FluentAssertions;
using RushOrder.Application.Products.Commands;

namespace RushOrder.Application.Tests.Products.Commands;

public sealed class SetProductOptionGroupsValidatorTests
{
    private static readonly SetProductOptionGroupsCommandValidator Validator = new();

    private static SetProductOptionGroupsCommand Command(ProductOptionGroupInput group) =>
        new(Guid.NewGuid(), [group]);

    private static ProductOptionGroupInput Group(
        string selection = "single", int? max = null, decimal supplement = 1.50m, string name = "Ración") =>
        new(null, name, selection, Required: true, max, [new ProductOptionInput(null, "Ración", supplement)]);

    [Fact]
    public void ValidGroup_Passes() =>
        Validator.Validate(Command(Group())).IsValid.Should().BeTrue();

    [Fact]
    public void EmptyList_RemovesEveryGroupAndPasses() =>
        Validator.Validate(new SetProductOptionGroupsCommand(Guid.NewGuid(), [])).IsValid.Should().BeTrue();

    [Theory]
    [InlineData("triple")]
    [InlineData("")]
    [InlineData("2")]
    public void UnknownSelection_Fails(string selection) =>
        Validator.Validate(Command(Group(selection))).IsValid.Should().BeFalse();

    [Fact]
    public void SingleChoiceWithALimit_Fails() =>
        Validator.Validate(Command(Group("single", max: 1))).IsValid.Should().BeFalse();

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.005)]
    public void InvalidSupplement_Fails(decimal supplement) =>
        Validator.Validate(Command(Group(supplement: supplement))).IsValid.Should().BeFalse();

    [Fact]
    public void BlankName_Fails() =>
        Validator.Validate(Command(Group(name: " "))).IsValid.Should().BeFalse();
}
