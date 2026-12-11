using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Payments.Commands;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Payments.Queries;

/// <summary>The ticket of a payment, for staff to print it, as many times as they need.</summary>
public record GetPaymentTicketQuery(Guid PaymentId) : IQuery<ReceiptData>;

public sealed class GetPaymentTicketQueryHandler : IRequestHandler<GetPaymentTicketQuery, ReceiptData>
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IRestaurantRepository _restaurants;
    private readonly ITableRepository _tables;

    public GetPaymentTicketQueryHandler(
        IPaymentRepository payments, IOrderRepository orders, IRestaurantRepository restaurants, ITableRepository tables)
    {
        _payments = payments;
        _orders = orders;
        _restaurants = restaurants;
        _tables = tables;
    }

    public async Task<ReceiptData> Handle(GetPaymentTicketQuery request, CancellationToken cancellationToken)
    {
        var payment = await _payments.GetByIdAsync(request.PaymentId, cancellationToken)
            ?? throw new NotFoundException(nameof(Payment), request.PaymentId);
        if (payment.TicketNumber is null)
            throw new BusinessRuleException("The payment has no ticket.", "ticket.not_issued");

        var orders = new List<Order>();
        foreach (var orderId in payment.OrderIds)
        {
            if (await _orders.GetByIdAsync(orderId, cancellationToken) is { } order) orders.Add(order);
        }
        if (orders.Count == 0) throw new NotFoundException(nameof(Order), payment.OrderIds[0]);

        var restaurant = await _restaurants.GetByIdAsync(orders[0].RestaurantId, cancellationToken)
            ?? throw new NotFoundException(nameof(Restaurant), orders[0].RestaurantId);
        var table = await _tables.GetByIdAsync(orders[0].TableId, cancellationToken);
        return PaymentReceipt.Build(payment, orders, restaurant, table?.Name);
    }
}
