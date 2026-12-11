using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Payments.Bill;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Payments.Commands;

/// <summary>
/// Stripe reports that a charge went through. This is the only way a guest's payment becomes
/// Completed; when it covers the rest of the bill, every order on it is paid.
/// </summary>
public record RecordPaymentSucceededCommand(string PaymentIntentId) : ICommand<Payment?>;

/// <summary>Stripe reports that a charge failed: the guest's part is free for them, or anyone, to try again.</summary>
public record RecordPaymentFailedCommand(string PaymentIntentId, string Reason) : ICommand<Payment?>;

public sealed class RecordPaymentSucceededCommandHandler : IRequestHandler<RecordPaymentSucceededCommand, Payment?>
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ICurrentTenantService _tenant;
    private readonly IBillNotifier _notifier;
    private readonly TicketIssuer _tickets;

    public RecordPaymentSucceededCommandHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        ICurrentTenantService tenant,
        IBillNotifier notifier,
        TicketIssuer tickets)
    {
        _tickets = tickets;
        _payments = payments;
        _orders = orders;
        _tenant = tenant;
        _notifier = notifier;
    }

    public async Task<Payment?> Handle(RecordPaymentSucceededCommand request, CancellationToken cancellationToken)
    {
        var payment = await _payments.GetByProviderPaymentIdAsync(request.PaymentIntentId, cancellationToken);
        if (payment is null) return null;
        // Stripe retries an event until it gets a 200, so the same success may arrive twice.
        if (payment.Status is PaymentStatus.Completed or PaymentStatus.Refunded) return payment;

        // The webhook carries no tenant; the payment proves which one it belongs to.
        _tenant.BindTenant(payment.TenantId);

        if (payment.TableId is not { } tableId)
        {
            payment.Complete(request.PaymentIntentId);
            return payment;
        }

        // Two guests' charges may land at the same moment; one at a time, each sees the other's.
        await _payments.LockBillAsync(tableId, cancellationToken);
        payment.Complete(request.PaymentIntentId);
        await _tickets.IssueAsync(payment, cancellationToken);

        var bill = await TableBillLoader.LoadAsync(_orders, _payments, payment.TenantId, tableId, cancellationToken);
        if (bill.IsSettled)
        {
            foreach (var order in bill.Orders)
                order.Pay();
        }

        _notifier.BillChanged(tableId);
        return payment;
    }
}

public sealed class RecordPaymentFailedCommandHandler : IRequestHandler<RecordPaymentFailedCommand, Payment?>
{
    private readonly IPaymentRepository _payments;
    private readonly ICurrentTenantService _tenant;
    private readonly IBillNotifier _notifier;

    public RecordPaymentFailedCommandHandler(
        IPaymentRepository payments,
        ICurrentTenantService tenant,
        IBillNotifier notifier)
    {
        _payments = payments;
        _tenant = tenant;
        _notifier = notifier;
    }

    public async Task<Payment?> Handle(RecordPaymentFailedCommand request, CancellationToken cancellationToken)
    {
        var payment = await _payments.GetByProviderPaymentIdAsync(request.PaymentIntentId, cancellationToken);
        // Only a payment still waiting can fail; one the guest dropped already freed its part.
        if (payment is null || payment.Status != PaymentStatus.Pending) return null;

        _tenant.BindTenant(payment.TenantId);
        payment.Fail(request.Reason);
        if (payment.TableId is { } tableId) _notifier.BillChanged(tableId);
        return payment;
    }
}
