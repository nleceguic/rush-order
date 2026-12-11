using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Orders.Commands;

public record RemoveOrderItemCommand(Guid OrderId, Guid ItemId) : ICommand<Unit>;

public sealed class RemoveOrderItemCommandValidator : AbstractValidator<RemoveOrderItemCommand>
{
    public RemoveOrderItemCommandValidator()
    {
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.ItemId).NotEmpty();
    }
}

public sealed class RemoveOrderItemCommandHandler : IRequestHandler<RemoveOrderItemCommand, Unit>
{
    private readonly IOrderRepository _orderRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IProductRepository _products;

    public RemoveOrderItemCommandHandler(
        IOrderRepository orderRepository,
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IProductRepository products)
    {
        _products = products;
        _orderRepository = orderRepository;
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(RemoveOrderItemCommand request, CancellationToken cancellationToken)
    {
        var order = await _orderRepository.GetByIdAsync(request.OrderId, cancellationToken)
            ?? throw new NotFoundException(nameof(Order), request.OrderId);

        if (order.Status != OrderStatus.Pending && order.Status != OrderStatus.Confirmed)
            throw new BusinessRuleException(
                $"Items can only be removed from Pending or Confirmed orders. Current status: {order.Status}.",
                "order.not_editable");

        if (order.Items.All(i => i.Id != request.ItemId))
            throw new NotFoundException(nameof(OrderItem), request.ItemId);

        // An order without dishes could be neither cooked nor charged.
        if (order.Items.Count == 1)
            throw new BusinessRuleException("The last item cannot be removed; cancel the order instead.", "order.last_item");

        await OrderPaymentGuard.EnsureNoPaymentsAsync(order, _paymentRepository, cancellationToken);

        var removed = order.Items.Single(i => i.Id == request.ItemId);
        await OrderStock.ReturnAsync(_products, [removed], cancellationToken);
        order.RemoveItem(request.ItemId);

        await _orderRepository.UpdateAsync(order, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}
