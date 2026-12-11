using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Payments.Commands;

/// <summary>
/// The receipt of one guest's payment. It lists what that guest paid for: their dishes when they
/// split by dish, the whole bill when they paid it all, and their share or the rest otherwise.
/// </summary>
internal static class PaymentReceipt
{
    public static ReceiptData Build(Payment payment, IReadOnlyList<Order> orders, Restaurant restaurant, string? tableName = null)
    {
        var currency = payment.Amount.Currency;
        var taxRate = orders[0].TaxRate;
        var allLines = orders.SelectMany(o => o.Items).ToList();

        IReadOnlyList<ReceiptLineItem> items = payment.SplitMode switch
        {
            BillSplitMode.Items => allLines
                .Where(i => payment.OrderItemIds.Contains(i.Id))
                .Select(Line)
                .ToList(),
            BillSplitMode.Equal =>
            [
                new ReceiptLineItem(
                    $"Parte de la cuenta (1 de {payment.SplitParts})", 1,
                    payment.Amount.Amount, payment.Amount.Amount, currency)
            ],
            _ when payment.Amount.Amount == orders.Sum(o => o.Total.Amount) => allLines.Select(Line).ToList(),
            // Paid what the others left: the dishes are on their receipts.
            _ =>
            [
                new ReceiptLineItem("Resto de la cuenta", 1, payment.Amount.Amount, payment.Amount.Amount, currency)
            ]
        };

        var paid = payment.Amount.Amount;
        var listed = items.Sum(i => i.LineTotal);

        return new ReceiptData(
            PaymentId: payment.Id,
            OrderNumber: string.Join(" ", orders.Select(o => o.OrderNumber.TrimStart('#'))),
            PaidAt: restaurant.LocalTime(payment.TicketIssuedAt ?? payment.UpdatedAt),
            RestaurantName: restaurant.Name,
            RestaurantAddress: restaurant.Address,
            RestaurantPhone: restaurant.Phone,
            RestaurantEmail: restaurant.Email,
            Items: items,
            Subtotal: listed,
            TaxAmount: Math.Round(paid * taxRate / (1 + taxRate), 2, MidpointRounding.AwayFromZero),
            TaxRate: taxRate,
            // Loyalty discounts and the last payer absorbing rounding show up as the gap between
            // the dishes listed and what was actually charged for them.
            DiscountAmount: Math.Max(0, listed - paid),
            TipAmount: payment.TipAmount.Amount,
            Total: payment.ChargedAmount.Amount,
            Currency: currency,
            Ticket: payment.TicketNumber is { } number && restaurant.CanIssueTickets
                ? new TicketIssuerData(
                    number, restaurant.LegalName!, restaurant.TaxId!, restaurant.FiscalAddress!, tableName ?? "",
                    payment.Method == PaymentMethod.Cash ? "Efectivo" : "Tarjeta")
                : null);
    }

    private static ReceiptLineItem Line(OrderItem item) =>
        new(item.Name, item.Quantity, item.UnitPrice.Amount, item.LineTotal.Amount, item.LineTotal.Currency);
}
