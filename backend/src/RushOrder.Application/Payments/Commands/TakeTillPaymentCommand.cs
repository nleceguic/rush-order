using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Payments.Bill;
using RushOrder.Application.Payments.DTOs;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.ValueObjects;

namespace RushOrder.Application.Payments.Commands;

/// <summary>
/// Staff take money for a table's bill at the till: cash, or a card charged on a terminal this
/// system does not talk to. The payment is complete at once, and when it covers the rest of the
/// bill every order on it is paid.
/// </summary>
/// <param name="RequestId">Made up by the caller, one per charge: sending it again after a lost
/// answer returns the first payment instead of taking another share.</param>
/// <param name="ExpectedAmount">What the screen showed; a bill that changed since is refused.</param>
public record TakeTillPaymentCommand(
    Guid TableId,
    Guid RequestId,
    BillSplitMode Mode,
    int? SplitParts,
    IReadOnlyList<Guid>? OrderItemIds,
    decimal TipAmount,
    decimal ExpectedAmount,
    PaymentMethod Method) : ICommand<TillPaymentDto>;

public sealed class TakeTillPaymentCommandValidator : AbstractValidator<TakeTillPaymentCommand>
{
    public TakeTillPaymentCommandValidator()
    {
        RuleFor(x => x.TableId).NotEmpty();
        RuleFor(x => x.RequestId).NotEmpty();
        RuleFor(x => x.Mode).IsInEnum();
        RuleFor(x => x.TipAmount).InclusiveBetween(0, StartBillPaymentCommandValidator.MaxTip)
            .Must(t => decimal.Round(t, 2) == t).WithMessage("The tip is in whole cents.");
        RuleFor(x => x.ExpectedAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Method).Must(m => m is PaymentMethod.Cash or PaymentMethod.Card)
            .WithMessage("The till takes cash or card.");
        RuleFor(x => x.SplitParts).NotNull().InclusiveBetween(TableBill.MinParts, TableBill.MaxParts)
            .When(x => x.Mode == BillSplitMode.Equal);
        RuleFor(x => x.OrderItemIds).NotEmpty().When(x => x.Mode == BillSplitMode.Items);
    }
}

public sealed class TakeTillPaymentCommandHandler : IRequestHandler<TakeTillPaymentCommand, TillPaymentDto>
{
    private readonly ITableRepository _tables;
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBillNotifier _notifier;
    private readonly ICurrentUserService _currentUser;
    private readonly TicketIssuer _tickets;

    public TakeTillPaymentCommandHandler(
        ITableRepository tables,
        IOrderRepository orders,
        IPaymentRepository payments,
        IUnitOfWork unitOfWork,
        IBillNotifier notifier,
        ICurrentUserService currentUser,
        TicketIssuer tickets)
    {
        _tickets = tickets;
        _currentUser = currentUser;
        _tables = tables;
        _orders = orders;
        _payments = payments;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    public async Task<TillPaymentDto> Handle(TakeTillPaymentCommand request, CancellationToken cancellationToken)
    {
        var table = await _tables.GetByIdAsync(request.TableId, cancellationToken)
            ?? throw new NotFoundException(nameof(Table), request.TableId);

        await _payments.LockBillAsync(table.Id, cancellationToken);
        var bill = await TableBillLoader.LoadAsync(_orders, _payments, table.TenantId, table.Id, cancellationToken);

        var reference = $"till-{request.RequestId:N}";
        var earlier = await _payments.GetByProviderPaymentIdAsync(reference, cancellationToken);
        if (earlier is not null)
        {
            if (earlier.TenantId != table.TenantId || earlier.TableId != table.Id)
                throw new BusinessRuleException("That charge belongs to another table.", "bill.request_reused");
            // The bill as it was settled is gone from the table, so nothing left of it means settled.
            return ToDto(earlier, remaining: bill.Remaining, settled: !bill.Orders.Any(o => earlier.OrderIds.Contains(o.Id)));
        }

        var quote = bill.Quote(request.Mode, request.SplitParts, request.OrderItemIds);
        if (quote.Amount != request.ExpectedAmount)
            throw new BusinessRuleException(
                $"The amount is now {quote.Amount:F2}, not {request.ExpectedAmount:F2}.", TableBill.Codes.AmountChanged);

        if (quote.Amount == 0)
            return await CloseWithoutPaymentAsync(table.Id, bill, request, cancellationToken);

        var payment = Payment.CreateForTableBill(
            table.TenantId,
            table.Id,
            bill.Orders.Select(o => o.Id).ToList(),
            request.Mode,
            new Money(quote.Amount, bill.Currency),
            new Money(request.TipAmount, bill.Currency),
            request.Method,
            Payment.TillProvider,
            quote.SplitParts,
            quote.OrderItemIds);
        payment.Complete(reference);
        if (_currentUser.UserId is { } cashier) payment.RecordTakenBy(cashier);
        await _tickets.IssueAsync(payment, cancellationToken);
        await _payments.AddAsync(payment, cancellationToken);

        var settled = bill.Paid + quote.Amount >= bill.Total;
        if (settled)
        {
            foreach (var order in bill.Orders)
                order.Pay();
        }

        _notifier.BillChanged(table.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(payment, settled ? 0 : bill.Remaining - quote.Amount, settled);
    }

    /// <summary>A bill of nothing moves no money, so no payment is recorded: its orders are just paid.</summary>
    private async Task<TillPaymentDto> CloseWithoutPaymentAsync(
        Guid tableId, TableBill bill, TakeTillPaymentCommand request, CancellationToken cancellationToken)
    {
        if (request.TipAmount > 0)
            throw new BusinessRuleException("A bill of nothing takes no tip.", TableBill.Codes.AmountChanged);

        foreach (var order in bill.Orders)
            order.Pay();
        _notifier.BillChanged(tableId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return new TillPaymentDto(Guid.Empty, request.Method.ToString(), 0, 0, 0, bill.Currency, 0, true);
    }

    private static TillPaymentDto ToDto(Payment payment, decimal remaining, bool settled) => new(
        payment.Id,
        payment.Method.ToString(),
        payment.Amount.Amount,
        payment.TipAmount.Amount,
        payment.ChargedAmount.Amount,
        payment.Amount.Currency,
        remaining,
        settled,
        payment.TicketNumber);
}
