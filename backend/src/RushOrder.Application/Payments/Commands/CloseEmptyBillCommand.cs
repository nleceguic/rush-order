using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Payments.Bill;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Payments.Commands;

/// <summary>
/// A guest closes a bill whose rounds add up to nothing, which no card payment can settle. It ends
/// as at the till: every order is paid, no payment is recorded, and the table goes to cleaning
/// once its last order is.
/// </summary>
public record CloseEmptyBillCommand(Guid TableId) : ICommand<Unit>;

public sealed class CloseEmptyBillCommandValidator : AbstractValidator<CloseEmptyBillCommand>
{
    public CloseEmptyBillCommandValidator() => RuleFor(x => x.TableId).NotEmpty();
}

public sealed class CloseEmptyBillCommandHandler : IRequestHandler<CloseEmptyBillCommand, Unit>
{
    private readonly ITableRepository _tables;
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IQrSessionContext _session;
    private readonly IBillNotifier _notifier;

    public CloseEmptyBillCommandHandler(
        ITableRepository tables,
        IOrderRepository orders,
        IPaymentRepository payments,
        IUnitOfWork unitOfWork,
        IQrSessionContext session,
        IBillNotifier notifier)
    {
        _tables = tables;
        _orders = orders;
        _payments = payments;
        _unitOfWork = unitOfWork;
        _session = session;
        _notifier = notifier;
    }

    public async Task<Unit> Handle(CloseEmptyBillCommand request, CancellationToken cancellationToken)
    {
        var table = await _tables.GetByIdAsync(request.TableId, cancellationToken);
        if (table is null || !_session.CanAccessTable(table.Id))
            throw new NotFoundException(nameof(Table), request.TableId);

        await _payments.LockBillAsync(table.Id, cancellationToken);
        var bill = await TableBillLoader.LoadAsync(_orders, _payments, table.TenantId, table.Id, cancellationToken);
        bill.CloseWithNothingToPay();

        _notifier.BillChanged(table.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
