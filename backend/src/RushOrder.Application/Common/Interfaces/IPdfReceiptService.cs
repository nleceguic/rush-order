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
    string Currency,
    // Set only on a payment with a ticket: then the document is a simplified invoice.
    TicketIssuerData? Ticket = null)
{
    // Total minus the tip and the VAT it contains: what the VAT rate was applied to.
    public decimal TaxableBase => Total - TipAmount - TaxAmount;
}

/// <param name="Method">How it was paid, as the guest reads it.</param>
public record TicketIssuerData(
    string Number, string LegalName, string TaxId, string FiscalAddress, string TableName, string Method);

public interface IPdfReceiptService
{
    byte[] GenerateReceipt(ReceiptData data);
}
