using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Tables.Commands;

public record MarkTableCleanCommand(Guid TableId) : ICommand<Unit>;

public sealed class MarkTableCleanCommandValidator : AbstractValidator<MarkTableCleanCommand>
{
    public MarkTableCleanCommandValidator() => RuleFor(x => x.TableId).NotEmpty();
}

public sealed class MarkTableCleanCommandHandler : IRequestHandler<MarkTableCleanCommand, Unit>
{
    private readonly ITableRepository _tables;
    private readonly IUnitOfWork _unitOfWork;

    public MarkTableCleanCommandHandler(ITableRepository tables, IUnitOfWork unitOfWork)
    {
        _tables = tables;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(MarkTableCleanCommand request, CancellationToken cancellationToken)
    {
        var table = await _tables.GetByIdAsync(request.TableId, cancellationToken)
            ?? throw new NotFoundException(nameof(Table), request.TableId);

        if (table.Status != TableStatus.Cleaning)
            throw new BusinessRuleException(
                $"Only a table waiting to be cleaned can be marked clean. Current status: {table.Status}.",
                "table_not_cleaning");

        table.MarkClean();

        await _tables.UpdateAsync(table, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
