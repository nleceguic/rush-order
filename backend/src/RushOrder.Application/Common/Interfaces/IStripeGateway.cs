namespace RushOrder.Application.Common.Interfaces;

public record StripeIntentResult(string PaymentIntentId, string ClientSecret);

public interface IStripeGateway
{
    /// <param name="paymentId">
    /// Our payment the intent belongs to. It goes into the intent's metadata and its idempotency
    /// key, so a retried request never opens a second intent for the same payment.
    /// </param>
    Task<StripeIntentResult> CreatePaymentIntentAsync(
        long amountCents,
        string currency,
        string? connectAccountId,
        Guid paymentId,
        Guid tableId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels an intent the guest gave up on, so it can no longer be charged. An intent that
    /// already went through is left alone: the webhook records it.
    /// </summary>
    Task CancelPaymentIntentAsync(string paymentIntentId, CancellationToken cancellationToken = default);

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
