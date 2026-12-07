namespace RushOrder.Application.Common.Interfaces;

public record ReceiptLineItem(string Name, int Quantity, decimal UnitPrice, decimal LineTotal, string Currency);

public record ReceiptData(
    Guid PaymentId,
    string OrderNumber,
    DateTimeOffset PaidAt,
    string RestaurantName,
    string RestaurantAddress,
    string RestaurantPhone,
    string RestaurantEmail,
    IReadOnlyList<ReceiptLineItem> Items,
    decimal Subtotal,
    decimal TaxAmount,
    decimal TaxRate,
    decimal DiscountAmount,
    decimal TipAmount,
    decimal Total,
    string Currency)
{
    // Total minus the tip and the VAT it contains: what the VAT rate was applied to.
    public decimal TaxableBase => Total - TipAmount - TaxAmount;
}

public interface IPdfReceiptService
{
    byte[] GenerateReceipt(ReceiptData data);
}
