namespace RushOrder.Application.Payments.DTOs;

public record PaymentDto(
    Guid Id,
    Guid? OrderId,
    Guid? TableId,
    IReadOnlyList<Guid> OrderIds,
    Guid? CustomerId,
    decimal Amount,
    decimal TipAmount,
    string Currency,
    string Method,
    string Provider,
    string? ProviderPaymentId,
    string Status,
    string? ReceiptUrl,
    string? FailureReason,
    DateTimeOffset CreatedAt)
{
    public static PaymentDto From(Domain.Entities.Payment payment) => new(
        payment.Id,
        payment.OrderId,
        payment.TableId,
        payment.OrderIds,
        payment.CustomerId,
        payment.Amount.Amount,
        payment.TipAmount.Amount,
        payment.Amount.Currency,
        payment.Method.ToString(),
        payment.Provider,
        payment.ProviderPaymentId,
        payment.Status.ToString(),
        payment.ReceiptUrl,
        payment.FailureReason,
        payment.CreatedAt);
}
