using MediatR;
using Microsoft.Extensions.Logging;
using RushOrder.Application.Payments.Commands;
using Microsoft.Extensions.Options;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Infrastructure.Settings;
using Stripe;
using Stripe.BillingPortal;

namespace RushOrder.Infrastructure.Services;

public sealed class StripeWebhookService : IStripeWebhookService
{
    private readonly StripeOptions _options;
    private readonly ISender _sender;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IRestaurantRepository _restaurantRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly INotificationService _notificationService;
    private readonly ISubscriptionService _subscriptionService;
    private readonly ILogger<StripeWebhookService> _logger;

    public StripeWebhookService(
        IOptions<StripeOptions> options,
        ISender sender,
        IPaymentRepository paymentRepository,
        IOrderRepository orderRepository,
        IRestaurantRepository restaurantRepository,
        ICustomerRepository customerRepository,
        INotificationService notificationService,
        ISubscriptionService subscriptionService,
        ILogger<StripeWebhookService> logger)
    {
        _options = options.Value;
        _sender = sender;
        _paymentRepository = paymentRepository;
        _orderRepository = orderRepository;
        _restaurantRepository = restaurantRepository;
        _customerRepository = customerRepository;
        _notificationService = notificationService;
        _subscriptionService = subscriptionService;
        _logger = logger;
    }

    public async Task ProcessAsync(string rawBody, string stripeSignature, CancellationToken cancellationToken = default)
    {
        Event stripeEvent;
        try
        {
            // The signature is always checked. Stripe sends events in the account's default API
            // version (stripe listen does too), which on a newer account is ahead of the one
            // Stripe.net is pinned to: see the version check below.
            stripeEvent = EventUtility.ConstructEvent(
                rawBody, stripeSignature, _options.WebhookSecret, throwOnApiVersionMismatch: false);
        }
        catch (StripeException ex)
        {
            _logger.LogWarning(ex, "Stripe webhook signature validation failed.");
            throw new InvalidOperationException("Invalid Stripe webhook signature.", ex);
        }

        // The payment intent fields read here are the same in every API version since the pinned
        // one. Invoices and subscriptions are not (newer versions moved the subscription off the
        // invoice), so those still need the pinned version: refusing them lets Stripe retry once
        // the endpoint is set to it, instead of acknowledging an event that would be misread.
        if (stripeEvent.ApiVersion != StripeConfiguration.ApiVersion
            && !stripeEvent.Type.StartsWith("payment_intent.", StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "Stripe webhook event {EventType} ({EventId}) uses API version {EventApiVersion}, not {PinnedApiVersion}.",
                stripeEvent.Type, stripeEvent.Id, stripeEvent.ApiVersion, StripeConfiguration.ApiVersion);
            throw new InvalidOperationException(
                $"Stripe webhook event {stripeEvent.Type} uses API version {stripeEvent.ApiVersion}; set the endpoint to {StripeConfiguration.ApiVersion}.");
        }

        _logger.LogInformation("Processing Stripe webhook event {EventType} ({EventId})", stripeEvent.Type, stripeEvent.Id);

        switch (stripeEvent.Type)
        {
            case "payment_intent.succeeded":
                await HandlePaymentSucceededAsync(stripeEvent, cancellationToken);
                break;

            case "payment_intent.payment_failed":
                await HandlePaymentFailedAsync(stripeEvent, cancellationToken);
                break;

            case "charge.dispute.created":
                await HandleDisputeCreatedAsync(stripeEvent, cancellationToken);
                break;

            case "invoice.payment_succeeded":
                await HandleInvoicePaymentSucceededAsync(stripeEvent, cancellationToken);
                break;

            case "invoice.payment_failed":
                await HandleInvoicePaymentFailedAsync(stripeEvent, cancellationToken);
                break;

            case "customer.subscription.deleted":
                await HandleSubscriptionDeletedAsync(stripeEvent, cancellationToken);
                break;

            default:
                _logger.LogDebug("Unhandled Stripe webhook event type: {EventType}", stripeEvent.Type);
                break;
        }
    }

    private async Task HandlePaymentSucceededAsync(Event stripeEvent, CancellationToken ct)
    {
        if (stripeEvent.Data.Object is not PaymentIntent intent) return;

        var payment = await _sender.Send(new RecordPaymentSucceededCommand(intent.Id), ct);
        if (payment is null)
        {
            _logger.LogWarning("No payment found for PaymentIntent {Id} in payment_intent.succeeded webhook.", intent.Id);
            return;
        }

        // Awaited: the request scope, and the DbContext the receipt reads, ends with the response.
        await TrySendReceiptAsync(payment, ct);
    }

    private async Task HandlePaymentFailedAsync(Event stripeEvent, CancellationToken ct)
    {
        if (stripeEvent.Data.Object is not PaymentIntent intent) return;

        var reason = intent.LastPaymentError?.Message ?? "Payment failed";
        var payment = await _sender.Send(new RecordPaymentFailedCommand(intent.Id, reason), ct);
        if (payment is null) return;

        await TrySendFailureNotificationAsync(payment, reason, ct);
    }

    private async Task HandleDisputeCreatedAsync(Event stripeEvent, CancellationToken ct)
    {
        var dispute = stripeEvent.Data.Object as Dispute;
        if (dispute is null) return;

        var payment = await _paymentRepository.GetByProviderPaymentIdAsync(dispute.PaymentIntentId, ct);
        if (payment is null) return;

        var order = await _orderRepository.GetByIdPublicAsync(payment.OrderIds.FirstOrDefault(), ct);
        var restaurant = order is not null
            ? await _restaurantRepository.GetByIdPublicAsync(order.RestaurantId, ct)
            : null;

        if (restaurant is not null && order is not null)
        {
            await _notificationService.SendDisputeAlertAsync(
                restaurant.Email,
                order.OrderNumber,
                dispute.Id,
                ct);
        }
    }

    // A guest with an account gets the receipt without asking; anonymous guests ask for it on the
    // success screen.
    private async Task TrySendReceiptAsync(Domain.Entities.Payment payment, CancellationToken ct)
    {
        try
        {
            if (!payment.CustomerId.HasValue || payment.Status != Domain.Enums.PaymentStatus.Completed) return;

            var customer = await _customerRepository.GetByIdPublicAsync(payment.CustomerId.Value, ct);
            if (customer?.Email is null) return;

            await _sender.Send(new EmailPaymentReceiptCommand(payment.Id, customer.Email.Value), ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send payment receipt for payment {PaymentId}.", payment.Id);
        }
    }

    private async Task HandleInvoicePaymentSucceededAsync(Event stripeEvent, CancellationToken ct)
    {
        var invoice = stripeEvent.Data.Object as Invoice;
        if (invoice?.SubscriptionId is null) return;

        var planId = Guid.Empty;
        if (invoice.Metadata?.TryGetValue("planId", out var planIdStr) == true)
            Guid.TryParse(planIdStr, out planId);

        var periodStart = new DateTimeOffset(invoice.PeriodStart, TimeSpan.Zero);
        var periodEnd = new DateTimeOffset(invoice.PeriodEnd, TimeSpan.Zero);

        await _subscriptionService.ActivateFromStripeAsync(
            invoice.SubscriptionId,
            invoice.CustomerId,
            planId,
            periodStart,
            periodEnd,
            ct);
    }

    private async Task HandleInvoicePaymentFailedAsync(Event stripeEvent, CancellationToken ct)
    {
        var invoice = stripeEvent.Data.Object as Invoice;
        if (invoice?.SubscriptionId is null) return;

        await _subscriptionService.SetPastDueAsync(invoice.SubscriptionId, ct);
    }

    private async Task HandleSubscriptionDeletedAsync(Event stripeEvent, CancellationToken ct)
    {
        var sub = stripeEvent.Data.Object as Stripe.Subscription;
        if (sub is null) return;

        await _subscriptionService.SuspendTenantForSubscriptionAsync(sub.Id, ct);
    }

    private async Task TrySendFailureNotificationAsync(Domain.Entities.Payment payment, string reason, CancellationToken ct)
    {
        try
        {
            if (!payment.CustomerId.HasValue) return;
            var customer = await _customerRepository.GetByIdPublicAsync(payment.CustomerId.Value, ct);
            if (customer?.Email is null) return;

            var orderId = payment.OrderIds.FirstOrDefault();
            var order = await _orderRepository.GetByIdPublicAsync(orderId, ct);
            if (order is null) return;

            await _notificationService.SendPaymentFailedAsync(customer.Email.Value, order.OrderNumber, reason, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send payment failure notification for payment {PaymentId}.", payment.Id);
        }
    }
}
