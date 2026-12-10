using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Tables.Commands;

/// <summary>Staff seat guests at a free or reserved table. The staff member becomes its waiter.</summary>
public record OpenTableCommand(Guid TableId, int GuestCount) : ICommand<Unit>;

public sealed class OpenTableCommandValidator : AbstractValidator<OpenTableCommand>
{
    public OpenTableCommandValidator()
    {
        RuleFor(x => x.TableId).NotEmpty();
        RuleFor(x => x.GuestCount).InclusiveBetween(1, 50);
    }
}

public sealed class OpenTableCommandHandler : IRequestHandler<OpenTableCommand, Unit>
{
    private readonly ITableRepository _tables;
    private readonly IReservationRepository _reservations;
    private readonly ICurrentUserService _currentUser;
    private readonly IUnitOfWork _unitOfWork;

    public OpenTableCommandHandler(
        ITableRepository tables,
        IReservationRepository reservations,
        ICurrentUserService currentUser,
        IUnitOfWork unitOfWork)
    {
        _tables = tables;
        _reservations = reservations;
        _currentUser = currentUser;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(OpenTableCommand request, CancellationToken cancellationToken)
    {
        var table = await _tables.GetByIdAsync(request.TableId, cancellationToken)
            ?? throw new NotFoundException(nameof(Table), request.TableId);

        if (!table.CanBeOpened)
            throw new BusinessRuleException($"Table is not free. Current status: {table.Status}.", "table_not_free");

        // Opening a table held for a reservation means those guests have arrived.
        if (table.Status == TableStatus.Reserved)
        {
            var reservation = await _reservations.GetNextAssignedToTableAsync(table.Id, cancellationToken);
            if (reservation is not null)
            {
                reservation.Seat(table.Id);
                await _reservations.UpdateAsync(reservation, cancellationToken);
            }
        }

        table.Open(request.GuestCount, _currentUser.UserId);

        await _tables.UpdateAsync(table, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
