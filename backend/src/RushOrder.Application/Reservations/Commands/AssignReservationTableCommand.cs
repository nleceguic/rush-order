using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Reservations.Commands;

/// <summary>Holds a table for a reservation before the guests arrive. The floor plan then shows
/// the booking on that table; the table keeps its status until they are seated.</summary>
public record AssignReservationTableCommand(Guid ReservationId, Guid TableId) : ICommand<Unit>;

public sealed class AssignReservationTableCommandValidator : AbstractValidator<AssignReservationTableCommand>
{
    public AssignReservationTableCommandValidator()
    {
        RuleFor(x => x.ReservationId).NotEmpty();
        RuleFor(x => x.TableId).NotEmpty();
    }
}

public sealed class AssignReservationTableCommandHandler : IRequestHandler<AssignReservationTableCommand, Unit>
{
    private readonly IReservationRepository _reservations;
    private readonly ITableRepository _tables;
    private readonly IUnitOfWork _unitOfWork;

    public AssignReservationTableCommandHandler(
        IReservationRepository reservations, ITableRepository tables, IUnitOfWork unitOfWork)
    {
        _reservations = reservations;
        _tables = tables;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(AssignReservationTableCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservations.GetByIdAsync(request.ReservationId, cancellationToken)
            ?? throw new NotFoundException(nameof(Reservation), request.ReservationId);
        var table = await _tables.GetByIdAsync(request.TableId, cancellationToken);
        if (table is null || table.RestaurantId != reservation.RestaurantId)
            throw new NotFoundException(nameof(Table), request.TableId);

        if (table.Capacity < reservation.PartySize)
            throw new BusinessRuleException(
                $"Table capacity ({table.Capacity}) is insufficient for party size ({reservation.PartySize}).",
                "reservation.table_too_small");

        try
        {
            reservation.AssignTable(table.Id);
        }
        catch (InvalidOperationException ex)
        {
            throw new BusinessRuleException(ex.Message, "reservation.not_editable");
        }

        await _reservations.UpdateAsync(reservation, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
