using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Orders.DTOs;

namespace RushOrder.Application.Orders.Queries;

// --- Query ---

/// <summary>
/// Public order status for the diner's tracking page. Authorised by the tracking token
/// returned from CreateOrder (the same token OrderTrackingHub checks), not by a JWT.
/// </summary>
public record GetOrderTrackingQuery(Guid OrderId, string TrackingToken) : IQuery<OrderTrackingDto?>;

// --- Handler ---

public sealed class GetOrderTrackingQueryHandler : IRequestHandler<GetOrderTrackingQuery, OrderTrackingDto?>
{
    private readonly IOrderVerificationService _verificationService;
    private readonly ITenantResolver _tenantResolver;
    private readonly ICurrentTenantService _currentTenant;
    private readonly IOrderRepository _orderRepository;

    public GetOrderTrackingQueryHandler(
        IOrderVerificationService verificationService,
        ITenantResolver tenantResolver,
        ICurrentTenantService currentTenant,
        IOrderRepository orderRepository)
    {
        _verificationService = verificationService;
        _tenantResolver = tenantResolver;
        _currentTenant = currentTenant;
        _orderRepository = orderRepository;
    }

    public async Task<OrderTrackingDto?> Handle(GetOrderTrackingQuery request, CancellationToken cancellationToken)
    {
        if (!_verificationService.VerifyToken(request.OrderId, request.TrackingToken))
            return null;

        if (!_currentTenant.TryBind(await _tenantResolver.FindByOrderAsync(request.OrderId, cancellationToken)))
            return null;

        var order = await _orderRepository.GetByIdAsync(request.OrderId, cancellationToken);
        if (order is null) return null;

        return new OrderTrackingDto(
            order.Id,
            order.OrderNumber,
            order.Status.ToString(),
            order.EstimatedReadyAt,
            order.CreatedAt,
            order.Items.Select(i => new OrderTrackingItemDto(i.Id, i.Name, i.Quantity)).ToList().AsReadOnly());
    }
}
