using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Tables.Commands;

/// <summary>
/// The guests of an occupied table move to a free one: their unpaid orders and open requests go
/// with them, and the table they leave is marked for cleaning.
/// </summary>
public record MoveTableCommand(Guid SourceTableId, Guid TargetTableId) : ICommand<Unit>;

public sealed class MoveTableCommandValidator : AbstractValidator<MoveTableCommand>
{
    public MoveTableCommandValidator()
    {
        RuleFor(x => x.SourceTableId).NotEmpty();
        RuleFor(x => x.TargetTableId).NotEmpty()
            .NotEqual(x => x.SourceTableId).WithMessage("Choose a different table.");
    }
}

public sealed class MoveTableCommandHandler : IRequestHandler<MoveTableCommand, Unit>
{
    private readonly ITableRepository _tables;
    private readonly IOrderRepository _orders;
    private readonly ITableServiceRequestRepository _requests;
    private readonly IUnitOfWork _unitOfWork;

    public MoveTableCommandHandler(
        ITableRepository tables,
        IOrderRepository orders,
        ITableServiceRequestRepository requests,
        IUnitOfWork unitOfWork)
    {
        _tables = tables;
        _orders = orders;
        _requests = requests;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(MoveTableCommand request, CancellationToken cancellationToken)
    {
        var source = await _tables.GetByIdAsync(request.SourceTableId, cancellationToken)
            ?? throw new NotFoundException(nameof(Table), request.SourceTableId);
        var target = await _tables.GetByIdAsync(request.TargetTableId, cancellationToken)
            ?? throw new NotFoundException(nameof(Table), request.TargetTableId);

        if (target.RestaurantId != source.RestaurantId)
            throw new BusinessRuleException("Both tables must belong to the same restaurant.");
        if (source.Status != TableStatus.Occupied)
            throw new BusinessRuleException(
                $"Only an occupied table can move. Current status: {source.Status}.", "table_not_occupied");
        if (target.Status != TableStatus.Free)
            throw new BusinessRuleException(
                $"Guests can only move to a free table. Current status: {target.Status}.", "table_not_free");

        foreach (var order in await _orders.GetUnpaidByTableAsync(source.TenantId, source.Id, cancellationToken))
            order.MoveToTable(target.Id);

        foreach (var type in Enum.GetValues<TableServiceRequestType>())
        {
            var open = await _requests.GetOpenByTableAsync(source.TenantId, source.Id, type, cancellationToken);
            open?.MoveToTable(target.Id);
        }

        target.TakeOverFrom(source);

        await _tables.UpdateAsync(source, cancellationToken);
        await _tables.UpdateAsync(target, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
