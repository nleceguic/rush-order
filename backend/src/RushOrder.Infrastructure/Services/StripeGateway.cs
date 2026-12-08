using Microsoft.Extensions.Options;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Infrastructure.Settings;
using Stripe;

namespace RushOrder.Infrastructure.Services;

public sealed class StripeGateway : IStripeGateway
{
    private readonly StripeOptions _options;

    public StripeGateway(IOptions<StripeOptions> options)
        => _options = options.Value;

    public async Task<StripeIntentResult> CreatePaymentIntentAsync(
        long amountCents,
        string currency,
        string? connectAccountId,
        Guid paymentId,
        Guid tableId,
        CancellationToken cancellationToken = default)
    {
        var createOptions = new PaymentIntentCreateOptions
        {
            Amount = amountCents,
            Currency = currency,
            Metadata = new Dictionary<string, string>
            {
                ["paymentId"] = paymentId.ToString(),
                ["tableId"] = tableId.ToString()
            },
            AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true }
        };

        var requestOptions = new RequestOptions { IdempotencyKey = $"payment-{paymentId}" };
        if (!string.IsNullOrEmpty(connectAccountId))
        {
            var fee = (long)(amountCents * _options.ApplicationFeePercent);
            createOptions.ApplicationFeeAmount = fee;
            createOptions.TransferData = new PaymentIntentTransferDataOptions
            {
                Destination = connectAccountId
            };
        }

        var service = new PaymentIntentService();
        var intent = await service.CreateAsync(createOptions, requestOptions, cancellationToken);

        return new StripeIntentResult(intent.Id, intent.ClientSecret);
    }

    public async Task CancelPaymentIntentAsync(
        string paymentIntentId,
        CancellationToken cancellationToken = default)
    {
        var service = new PaymentIntentService();
        try
        {
            await service.CancelAsync(paymentIntentId, null, null, cancellationToken);
        }
        catch (StripeException ex) when (ex.StripeError?.Code == "payment_intent_unexpected_state")
        {
            // Already succeeded, failed for good or cancelled: nothing left to stop.
        }
    }

    public async Task<string> CreateRefundAsync(
        string paymentIntentId,
        long? amountCents,
        string reason,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var options = new RefundCreateOptions
        {
            PaymentIntent = paymentIntentId,
            Amount = amountCents,
            Reason = reason
        };
        var service = new RefundService();
        var refund = await service.CreateAsync(
            options, new RequestOptions { IdempotencyKey = idempotencyKey }, cancellationToken);
        return refund.Id;
    }
}
