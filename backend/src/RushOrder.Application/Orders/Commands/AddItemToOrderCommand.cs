using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Orders.Commands;

// --- Command ---

public record AddItemToOrderCommand(
    Guid OrderId,
    Guid ProductId,
    int Quantity,
    string? Notes = null,
    IReadOnlyList<Guid>? OptionIds = null) : ICommand<Unit>;

// --- Validator ---

public sealed class AddItemToOrderCommandValidator : AbstractValidator<AddItemToOrderCommand>
{
    public AddItemToOrderCommandValidator()
    {
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.Quantity).InclusiveBetween(1, 50);
        RuleFor(x => x.Notes)
            .MaximumLength(OrderItemPricing.MaxNotesLength)
            .WithMessage($"Notes for the kitchen are at most {OrderItemPricing.MaxNotesLength} characters.");
        RuleFor(x => x.OptionIds)
            .Must(ids => ids is null || ids.Count <= OrderItemPricing.MaxOptionIds)
            .WithMessage("Too many options on one item.");
    }
}

// --- Handler ---

public sealed class AddItemToOrderCommandHandler : IRequestHandler<AddItemToOrderCommand, Unit>
{
    private readonly IOrderRepository _orderRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IQrSessionContext _session;
    private readonly ICategoryRepository _categoryRepository;

    public AddItemToOrderCommandHandler(
        IOrderRepository orderRepository,
        IProductRepository productRepository,
        IUnitOfWork unitOfWork,
        IQrSessionContext session,
        ICategoryRepository categoryRepository)
    {
        _session = session;
        _categoryRepository = categoryRepository;
        _orderRepository = orderRepository;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(AddItemToOrderCommand request, CancellationToken cancellationToken)
    {
        var order = await _orderRepository.GetByIdAsync(request.OrderId, cancellationToken)
            ?? throw new NotFoundException(nameof(Order), request.OrderId);

        if (!_session.CanAccessTable(order.TableId))
            throw new NotFoundException(nameof(Order), request.OrderId);

        if (order.Status != OrderStatus.Pending && order.Status != OrderStatus.Confirmed)
            throw new BusinessRuleException(
                $"Items can only be added to Pending or Confirmed orders. Current status: {order.Status}.",
                "order.not_editable");

        if (order.IsPaid)
            throw new BusinessRuleException("The order is already paid.", "order.not_editable");

        var product = await _productRepository.GetByIdAsync(request.ProductId, cancellationToken)
            ?? throw new NotFoundException(nameof(Product), request.ProductId);

        if (!product.IsAvailable
            || (_session.IsGuest && !await _categoryRepository.IsOnPublicMenuAsync(product.CategoryId, cancellationToken)))
            throw new BusinessRuleException($"Product '{product.Name}' is not available.");

        var priced = OrderItemPricing.PriceFor(product, request.OptionIds);
        order.AddItem(product.Id, product.Name, priced.UnitPrice, request.Quantity, request.Notes, priced.Modifiers, priced.OptionIds);
        await OrderStock.TakeAsync(_productRepository, product.Id, request.Quantity, cancellationToken);

        await _orderRepository.UpdateAsync(order, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}
