using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Tables.Commands;

public record TableLayoutInput(Guid TableId, double X, double Y, double Width, double Height, TableShape Shape);

/// <summary>Saves the position, size and shape of several tables at once, all or nothing.</summary>
public record SaveFloorPlanLayoutCommand(Guid RestaurantId, IReadOnlyList<TableLayoutInput> Tables) : ICommand<Unit>;

public sealed class SaveFloorPlanLayoutCommandValidator : AbstractValidator<SaveFloorPlanLayoutCommand>
{
    public SaveFloorPlanLayoutCommandValidator()
    {
        RuleFor(x => x.RestaurantId).NotEmpty();
        RuleFor(x => x.Tables).NotEmpty()
            .Must(t => t.Select(i => i.TableId).Distinct().Count() == t.Count)
            .WithMessage("Each table can appear only once.");
        RuleForEach(x => x.Tables).ChildRules(t =>
        {
            t.RuleFor(i => i.TableId).NotEmpty();
            t.RuleFor(i => i.X).GreaterThanOrEqualTo(0);
            t.RuleFor(i => i.Y).GreaterThanOrEqualTo(0);
            t.RuleFor(i => i.Width).InclusiveBetween(Table.MinSize, Table.MaxSize);
            t.RuleFor(i => i.Height).InclusiveBetween(Table.MinSize, Table.MaxSize);
            t.RuleFor(i => i.Shape).IsInEnum();
        });
    }
}

public sealed class SaveFloorPlanLayoutCommandHandler : IRequestHandler<SaveFloorPlanLayoutCommand, Unit>
{
    private readonly ITableRepository _tables;
    private readonly IUnitOfWork _unitOfWork;

    public SaveFloorPlanLayoutCommandHandler(ITableRepository tables, IUnitOfWork unitOfWork)
    {
        _tables = tables;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(SaveFloorPlanLayoutCommand request, CancellationToken cancellationToken)
    {
        var tables = (await _tables.GetByIdsAsync(request.Tables.Select(t => t.TableId), cancellationToken))
            .ToDictionary(t => t.Id);

        foreach (var input in request.Tables)
        {
            if (!tables.TryGetValue(input.TableId, out var table) || table.RestaurantId != request.RestaurantId)
                throw new NotFoundException(nameof(Table), input.TableId);

            table.SetLayout(input.X, input.Y, input.Width, input.Height, input.Shape);
            await _tables.UpdateAsync(table, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
