using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Payments.Commands;

/// <summary>Sends the guest a PDF receipt of what they paid, to an address they type after paying.</summary>
public record EmailPaymentReceiptCommand(Guid PaymentId, string Email) : ICommand<Unit>;

public sealed class EmailPaymentReceiptCommandValidator : AbstractValidator<EmailPaymentReceiptCommand>
{
    public EmailPaymentReceiptCommandValidator()
    {
        RuleFor(x => x.PaymentId).NotEmpty();
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
    }
}

public sealed class EmailPaymentReceiptCommandHandler : IRequestHandler<EmailPaymentReceiptCommand, Unit>
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IRestaurantRepository _restaurants;
    private readonly IPdfReceiptService _pdf;
    private readonly INotificationService _notifications;
    private readonly IQrSessionContext _session;

    public EmailPaymentReceiptCommandHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        IRestaurantRepository restaurants,
        IPdfReceiptService pdf,
        INotificationService notifications,
        IQrSessionContext session)
    {
        _payments = payments;
        _orders = orders;
        _restaurants = restaurants;
        _pdf = pdf;
        _notifications = notifications;
        _session = session;
    }

    public async Task<Unit> Handle(EmailPaymentReceiptCommand request, CancellationToken cancellationToken)
    {
        var payment = await _payments.GetByIdAsync(request.PaymentId, cancellationToken);
        if (payment?.TableId is not { } tableId || !_session.CanAccessTable(tableId))
            throw new NotFoundException(nameof(Payment), request.PaymentId);
        if (payment.Status != PaymentStatus.Completed)
            throw new BusinessRuleException("Only a completed payment has a receipt.");
        if (payment.ReceiptEmailedAt is not null)
            throw new BusinessRuleException("The receipt was already sent.", "receipt.already_sent");

        var orders = new List<Order>();
        foreach (var orderId in payment.OrderIds)
        {
            if (await _orders.GetByIdAsync(orderId, cancellationToken) is { } order)
                orders.Add(order);
        }
        if (orders.Count == 0) throw new NotFoundException(nameof(Order), payment.OrderIds.FirstOrDefault());

        var restaurant = await _restaurants.GetByIdPublicAsync(orders[0].RestaurantId, cancellationToken)
            ?? throw new NotFoundException(nameof(Restaurant), orders[0].RestaurantId);

        var receipt = PaymentReceipt.Build(payment, orders, restaurant);
        payment.MarkReceiptEmailed();
        await _notifications.SendPaymentReceiptAsync(
            request.Email.Trim(), receipt.OrderNumber, _pdf.GenerateReceipt(receipt), cancellationToken);
        return Unit.Value;
    }
}
