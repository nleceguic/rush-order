using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Payments.Commands;

/// <summary>
/// The guest closed the card sheet or Stripe refused the card before charging: their part goes
/// back to the table at once instead of waiting for the reservation to lapse.
/// </summary>
public record CancelBillPaymentCommand(Guid PaymentId) : ICommand<Unit>;

public sealed class CancelBillPaymentCommandHandler : IRequestHandler<CancelBillPaymentCommand, Unit>
{
    private readonly IPaymentRepository _payments;
    private readonly IStripeGateway _stripe;
    private readonly IQrSessionContext _session;
    private readonly IBillNotifier _notifier;

    public CancelBillPaymentCommandHandler(
        IPaymentRepository payments,
        IStripeGateway stripe,
        IQrSessionContext session,
        IBillNotifier notifier)
    {
        _payments = payments;
        _stripe = stripe;
        _session = session;
        _notifier = notifier;
    }

    public async Task<Unit> Handle(CancelBillPaymentCommand request, CancellationToken cancellationToken)
    {
        var payment = await _payments.GetByIdAsync(request.PaymentId, cancellationToken);
        if (payment?.TableId is not { } tableId || !_session.CanAccessTable(tableId))
            throw new NotFoundException(nameof(Payment), request.PaymentId);

        if (payment.Status != PaymentStatus.Pending) return Unit.Value;

        // Stop the intent first: once cancelled at Stripe it can no longer be charged, so freeing
        // the part here cannot lead to paying it twice.
        if (payment.ProviderPaymentId is not null)
            await _stripe.CancelPaymentIntentAsync(payment.ProviderPaymentId, cancellationToken);

        payment.Cancel();
        _notifier.BillChanged(tableId);
        return Unit.Value;
    }
}
