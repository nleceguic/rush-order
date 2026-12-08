using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Customers.Accounts;

public record CustomerOrderItemDto(
    Guid ProductId,
    string Name,
    int Quantity,
    decimal UnitPrice,
    string? Notes,
    IReadOnlyList<string> Modifiers,
    IReadOnlyList<Guid> OptionIds);

// Status is the domain name (Pending, Preparing, Paid…); the app words it.
public record CustomerOrderDto(
    Guid Id,
    string OrderNumber,
    Guid RestaurantId,
    string RestaurantName,
    DateTimeOffset CreatedAt,
    string Status,
    decimal Total,
    string Currency,
    IReadOnlyList<CustomerOrderItemDto> Items);

public record GetCustomerOrderHistoryQuery(Guid CustomerId) : IQuery<IReadOnlyList<CustomerOrderDto>>;

public sealed class GetCustomerOrderHistoryQueryHandler
    : IRequestHandler<GetCustomerOrderHistoryQuery, IReadOnlyList<CustomerOrderDto>>
{
    // Enough to find "what we had last time" without paging.
    public const int MaxOrders = 30;

    private readonly ICustomerRepository _customerRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IRestaurantRepository _restaurantRepository;

    public GetCustomerOrderHistoryQueryHandler(
        ICustomerRepository customerRepository,
        IOrderRepository orderRepository,
        IRestaurantRepository restaurantRepository)
    {
        _customerRepository = customerRepository;
        _orderRepository = orderRepository;
        _restaurantRepository = restaurantRepository;
    }

    public async Task<IReadOnlyList<CustomerOrderDto>> Handle(
        GetCustomerOrderHistoryQuery request, CancellationToken cancellationToken)
    {
        var customer = await _customerRepository.GetByIdAsync(request.CustomerId, cancellationToken);
        if (customer is null || !customer.HasAccount)
            throw new NotFoundException(nameof(Customer), request.CustomerId);

        var orders = await _orderRepository.GetRecentByCustomerAsync(customer.Id, MaxOrders, cancellationToken);

        var restaurantNames = new Dictionary<Guid, string>();
        foreach (var restaurantId in orders.Select(o => o.RestaurantId).Distinct())
        {
            var restaurant = await _restaurantRepository.GetByIdPublicAsync(restaurantId, cancellationToken);
            restaurantNames[restaurantId] = restaurant?.Name ?? string.Empty;
        }

        return orders
            .Select(o => new CustomerOrderDto(
                o.Id,
                o.OrderNumber,
                o.RestaurantId,
                restaurantNames[o.RestaurantId],
                o.CreatedAt,
                o.Status.ToString(),
                o.Total.Amount,
                o.Total.Currency,
                o.Items
                    .Select(i => new CustomerOrderItemDto(
                        i.ProductId, i.Name, i.Quantity, i.UnitPrice.Amount, i.Notes, i.Modifiers, i.OptionIds))
                    .ToList()))
            .ToList();
    }
}
