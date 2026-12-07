namespace RushOrder.Application.Common.Interfaces;

public record StripeIntentResult(string PaymentIntentId, string ClientSecret);

public interface IStripeGateway
{
    Task<StripeIntentResult> CreatePaymentIntentAsync(
        long amountCents,
        string currency,
        string? connectAccountId,
        Guid orderId,
        CancellationToken cancellationToken = default);

    Task<string> GetPaymentIntentStatusAsync(string paymentIntentId, CancellationToken cancellationToken = default);

    /// <param name="idempotencyKey">
    /// Stripe returns the first refund again for a repeated key, so a retried request cannot
    /// refund twice.
    /// </param>
    Task<string> CreateRefundAsync(
        string paymentIntentId,
        long? amountCents,
        string reason,
        string idempotencyKey,
        CancellationToken cancellationToken = default);
}
