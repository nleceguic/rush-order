using FluentAssertions;
using RushOrder.Application.Auth.Commands;
using RushOrder.Application.Terminals;

namespace RushOrder.Application.Tests.Terminals;

public sealed class PinPolicyTests
{
    [Theory]
    [InlineData("1234")]
    [InlineData("12345")]
    [InlineData("123456")]
    public void FourToSixDigits_AreValid(string pin)
    {
        PinPolicy.IsValid(pin).Should().BeTrue();
        new SetOwnPinCommandValidator().Validate(new SetOwnPinCommand(pin)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("1234567")]
    [InlineData("12a4")]
    [InlineData("12 4")]
    [InlineData("١٢٣٤")]
    public void AnythingElse_IsRejected(string pin)
    {
        PinPolicy.IsValid(pin).Should().BeFalse();
        new SetOwnPinCommandValidator().Validate(new SetOwnPinCommand(pin)).IsValid.Should().BeFalse();
    }
}
