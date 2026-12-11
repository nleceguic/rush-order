using FluentAssertions;
using RushOrder.Domain.ValueObjects;

namespace RushOrder.Domain.Tests.ValueObjects;

public sealed class SpanishTaxIdTests
{
    [Theory]
    [InlineData("12345678Z", "12345678Z")]
    [InlineData("x1234567l", "X1234567L")]
    [InlineData("B-12.345.674", "B12345674")]
    [InlineData("A58818501", "A58818501")]
    [InlineData("Q2826000H", "Q2826000H")]
    public void AValidId_IsWrittenWithoutSeparators(string raw, string expected) =>
        SpanishTaxId.Normalise(raw).Should().Be(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345678A")]
    [InlineData("B12345678")]
    [InlineData("1234567Z")]
    [InlineData("BANANA123")]
    [InlineData("ÑÑÑÑÑÑÑÑÑ")]
    public void AnythingElse_IsRefused(string? raw) => SpanishTaxId.Normalise(raw).Should().BeNull();
}
