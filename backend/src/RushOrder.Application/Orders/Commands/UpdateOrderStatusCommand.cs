using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Orders.Commands;

// --- Command ---

public record UpdateOrderStatusCommand(
    Guid OrderId,
    OrderStatus NewStatus,
    string? Note) : ICommand<Unit>;

// --- Validator ---

public sealed class UpdateOrderStatusCommandValidator : AbstractValidator<UpdateOrderStatusCommand>
{
    public UpdateOrderStatusCommandValidator()
    {
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.NewStatus).IsInEnum();
        When(x => x.NewStatus == OrderStatus.Cancelled, () =>
            RuleFor(x => x.Note).NotEmpty().WithMessage("A cancellation note is required."));
    }
}

// --- Handler ---

public sealed class UpdateOrderStatusCommandHandler : IRequestHandler<UpdateOrderStatusCommand, Unit>
{
    private readonly IOrderRepository _orderRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICustomerRepository _customerRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IProductRepository _products;

    public UpdateOrderStatusCommandHandler(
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

    public async Task<Unit> Handle(UpdateOrderStatusCommand request, CancellationToken cancellationToken)
    {
        var order = await _orderRepository.GetByIdAsync(request.OrderId, cancellationToken)
            ?? throw new NotFoundException(nameof(Order), request.OrderId);

        if (request.NewStatus == OrderStatus.Cancelled)
            await OrderPaymentGuard.EnsureNoPaymentsAsync(order, _paymentRepository, cancellationToken);

        try
        {
            await ApplyAsync(order, request, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            // Usually someone else moved the order first, from another terminal.
            throw new BusinessRuleException(ex.Message, "order.invalid_transition");
        }

        await _orderRepository.UpdateAsync(order, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }

    // Domain methods enforce valid state transitions and raise OrderStatusChangedEvent
    private async Task ApplyAsync(Order order, UpdateOrderStatusCommand request, CancellationToken cancellationToken)
    {
        switch (request.NewStatus)
        {
            case OrderStatus.Confirmed:
                order.Confirm();
                break;
            case OrderStatus.Preparing:
                order.StartPreparation();
                break;
            case OrderStatus.Ready:
                order.MarkReady();
                break;
            case OrderStatus.Served:
                order.MarkServed();
                break;
            case OrderStatus.Paid:
                // Without a payment behind it, the till would not match the orders.
                throw new BusinessRuleException("An order is paid by charging its table's bill.", "order.pay_through_bill");
            case OrderStatus.Cancelled:
                // Dishes the kitchen has not started go back into stock; cooked ones are gone.
                var untouched = order.Status is OrderStatus.Pending or OrderStatus.Confirmed;
                order.Cancel(request.Note!);
                if (untouched) await OrderStock.ReturnAsync(_products, order.Items, cancellationToken);
                await RedeemedPointsRefund.ReturnToCustomerAsync(order, _customerRepository, cancellationToken);
                break;
            default:
                throw new BusinessRuleException($"Cannot manually transition to status '{request.NewStatus}'.");
        }
    }
}
