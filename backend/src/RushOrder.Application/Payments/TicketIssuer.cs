using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Payments;

/// <summary>Numbers the ticket of a payment in the transaction that completes it. A restaurant that
/// has not given its fiscal data charges without one.</summary>
public sealed class TicketIssuer
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IRestaurantRepository _restaurants;
    private readonly TimeProvider _time;

    public TicketIssuer(
        IPaymentRepository payments, IOrderRepository orders, IRestaurantRepository restaurants, TimeProvider time)
    {
        _payments = payments;
        _orders = orders;
        _restaurants = restaurants;
        _time = time;
    }

    public async Task IssueAsync(Payment payment, CancellationToken cancellationToken)
    {
        if (payment.TicketNumber is not null || payment.OrderIds.Length == 0) return;
        if (await _orders.GetByIdPublicAsync(payment.OrderIds[0], cancellationToken) is not { } order) return;

        var restaurant = await _restaurants.GetByIdPublicAsync(order.RestaurantId, cancellationToken);
        if (restaurant is not { CanIssueTickets: true }) return;

        var now = _time.GetUtcNow();
        var year = restaurant.LocalTime(now).Year;
        payment.IssueTicket(
            restaurant.Id, year,
            await _payments.TakeNextTicketSequenceAsync(restaurant.Id, year, cancellationToken), now);
    }
}
