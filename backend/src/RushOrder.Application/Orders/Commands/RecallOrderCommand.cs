using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Orders.Commands;

/// <summary>Takes an order marked ready by mistake back to the kitchen.</summary>
public record RecallOrderCommand(Guid OrderId) : ICommand<Unit>;

public sealed class RecallOrderCommandValidator : AbstractValidator<RecallOrderCommand>
{
    public RecallOrderCommandValidator() => RuleFor(x => x.OrderId).NotEmpty();
}

public sealed class RecallOrderCommandHandler : IRequestHandler<RecallOrderCommand, Unit>
{
    private readonly IOrderRepository _orders;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _time;

    public RecallOrderCommandHandler(IOrderRepository orders, IUnitOfWork unitOfWork, TimeProvider time)
    {
        _orders = orders;
        _unitOfWork = unitOfWork;
        _time = time;
    }

    public async Task<Unit> Handle(RecallOrderCommand request, CancellationToken cancellationToken)
    {
        var order = await _orders.GetByIdAsync(request.OrderId, cancellationToken)
            ?? throw new NotFoundException(nameof(Order), request.OrderId);

        try
        {
            order.Recall();
        }
        catch (InvalidOperationException ex)
        {
            throw new BusinessRuleException(ex.Message, "order.invalid_transition");
        }

        var changes = await _orders.GetLastStatusChangesAsync([order.Id], cancellationToken);
        if (!changes.TryGetValue(order.Id, out var readyAt) || !Order.CanRecall(readyAt, _time.GetUtcNow()))
            throw new BusinessRuleException("The order has been ready for too long to take it back.", "order.recall_expired");

        await _orders.UpdateAsync(order, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
