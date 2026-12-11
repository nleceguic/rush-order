using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Orders.Commands;

// --- Command ---

public record CancelOrderCommand(
    Guid OrderId,
    string Reason) : ICommand<Unit>;

// --- Validator ---

public sealed class CancelOrderCommandValidator : AbstractValidator<CancelOrderCommand>
{
    public CancelOrderCommandValidator()
    {
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

// --- Handler ---

public sealed class CancelOrderCommandHandler : IRequestHandler<CancelOrderCommand, Unit>
{
    private readonly IOrderRepository _orderRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICustomerRepository _customerRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IProductRepository _products;

    public CancelOrderCommandHandler(
        IOrderRepository orderRepository,
        IUnitOfWork unitOfWork,
        ICustomerRepository customerRepository,
        IPaymentRepository paymentRepository,
        IProductRepository products)
    {
        _products = products;
        _paymentRepository = paymentRepository;
        _orderRepository = orderRepository;
        _unitOfWork = unitOfWork;
        _customerRepository = customerRepository;
    }

    public async Task<Unit> Handle(CancelOrderCommand request, CancellationToken cancellationToken)
    {
        var order = await _orderRepository.GetByIdAsync(request.OrderId, cancellationToken)
            ?? throw new NotFoundException(nameof(Order), request.OrderId);

        if (order.Status != OrderStatus.Pending && order.Status != OrderStatus.Confirmed)
            throw new BusinessRuleException(
                $"Orders can only be cancelled when Pending or Confirmed. Current status: {order.Status}.",
                "order.not_editable");

        await OrderPaymentGuard.EnsureNoPaymentsAsync(order, _paymentRepository, cancellationToken);

        order.Cancel(request.Reason);
        await OrderStock.ReturnAsync(_products, order.Items, cancellationToken);
        await RedeemedPointsRefund.ReturnToCustomerAsync(order, _customerRepository, cancellationToken);

        await _orderRepository.UpdateAsync(order, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}
