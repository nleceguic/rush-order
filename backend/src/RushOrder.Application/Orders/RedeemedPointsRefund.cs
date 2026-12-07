using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Orders;

// Points spent on an order go back to the customer when the order is cancelled,
// in the same transaction as the cancellation.
public static class RedeemedPointsRefund
{
    public static async Task ReturnToCustomerAsync(
        Order order,
        ICustomerRepository customerRepository,
        CancellationToken cancellationToken)
    {
        if (order.RedeemedPoints <= 0 || order.CustomerId is not { } customerId)
            return;

        var customer = await customerRepository.GetByIdPublicAsync(customerId, cancellationToken);
        if (customer is null)
            return;

        customer.AddLoyaltyPoints(order.RedeemedPoints);
        await customerRepository.UpdateAsync(customer, cancellationToken);
    }
}
