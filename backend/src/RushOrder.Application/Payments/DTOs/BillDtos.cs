namespace RushOrder.Application.Payments.DTOs;

/// <summary>The table's bill as a guest sees it: what is owed, paid and being paid right now.</summary>
public record TableBillDto(
    Guid TableId,
    string TableName,
    int Rounds,
    string Currency,
    decimal Total,
    decimal Paid,
    decimal Reserved,
    decimal Remaining,
    bool IsSettled,
    string? SplitMode,
    int? SplitParts,
    int EqualSharesTaken,
    IReadOnlyList<BillLineDto> Lines,
    // The VAT already inside Total, as recorded on each order. The rate is null if they differ.
    decimal TaxAmount,
    decimal? TaxRate);

public record BillLineDto(
    Guid OrderItemId,
    Guid OrderId,
    string Name,
    int Quantity,
    IReadOnlyList<string> Modifiers,
    decimal LineTotal,
    string State);

/// <summary>A payment the guest has started; the client secret lets Stripe confirm it on the phone.</summary>
public record BillPaymentStartedDto(
    Guid PaymentId,
    string ClientSecret,
    decimal Amount,
    decimal TipAmount,
    decimal ChargedAmount,
    string Currency);

/// <summary>Money taken by staff towards a table's bill, and what is left of it.</summary>
public record TillPaymentDto(
    Guid PaymentId,
    string Method,
    decimal Amount,
    decimal TipAmount,
    decimal ChargedAmount,
    string Currency,
    decimal Remaining,
    bool IsSettled,
    // Null when the restaurant has not given its fiscal data.
    string? TicketNumber = null);

/// <summary>Where a guest's payment stands. Only the Stripe webhook moves it to Completed or Failed.</summary>
public record BillPaymentDto(
    Guid Id,
    Guid? TableId,
    string Status,
    string? SplitMode,
    decimal Amount,
    decimal TipAmount,
    decimal ChargedAmount,
    string Currency,
    string? FailureReason,
    bool ReceiptEmailed,
    // The rounds the payment went towards, oldest first.
    IReadOnlyList<Guid> OrderIds)
{
    public static BillPaymentDto From(Domain.Entities.Payment payment) => new(
        payment.Id,
        payment.TableId,
        payment.Status.ToString(),
        payment.SplitMode?.ToString(),
        payment.Amount.Amount,
        payment.TipAmount.Amount,
        payment.ChargedAmount.Amount,
        payment.Amount.Currency,
        payment.FailureReason,
        payment.ReceiptEmailedAt is not null,
        payment.OrderIds);
}
