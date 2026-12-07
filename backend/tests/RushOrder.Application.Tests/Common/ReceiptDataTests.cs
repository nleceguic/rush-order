using FluentAssertions;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Tests.Common;

public sealed class ReceiptDataTests
{
    [Fact]
    public void TaxableBase_ExcludesTipAndIncludedVat()
    {
        // 21 EUR order, 2 EUR points discount, 1.73 EUR VAT inside the 19 EUR paid, 2 EUR tip
        var receipt = new ReceiptData(
            Guid.NewGuid(), "#2026-0001", DateTimeOffset.UtcNow,
            "El Restaurante", "Calle 1", "+34600000000", "test@r.com", [],
            Subtotal: 21m, TaxAmount: 1.73m, TaxRate: 0.10m, DiscountAmount: 2m,
            TipAmount: 2m, Total: 21m, Currency: "EUR");

        receipt.TaxableBase.Should().Be(17.27m);
        (receipt.TaxableBase + receipt.TaxAmount + receipt.TipAmount).Should().Be(receipt.Total);
    }
}
