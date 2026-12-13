using System.Globalization;
using RushOrder.Infrastructure.Services;

namespace RushOrder.API.IntegrationTests.Payments;

// The API runs with the invariant culture in its container; a receipt still reads in Spanish.
public sealed class ReceiptTextTests
{
    [Theory]
    [InlineData("1.5", "EUR", "1,50 €")]
    [InlineData("1234.5", "EUR", "1.234,50 €")]
    [InlineData("8", "USD", "8,00 USD")]
    public void Money_ReadsAsSpanishAmounts(string amount, string currency, string expected) =>
        ReceiptText.Money(decimal.Parse(amount, CultureInfo.InvariantCulture), currency).Should().Be(expected);

    [Theory]
    [InlineData("0.10", "10 %")]
    [InlineData("0.055", "5,5 %")]
    public void VatRate_ReadsAsASpanishPercentage(string rate, string expected) =>
        ReceiptText.VatRate(decimal.Parse(rate, CultureInfo.InvariantCulture)).Should().Be(expected);
}
