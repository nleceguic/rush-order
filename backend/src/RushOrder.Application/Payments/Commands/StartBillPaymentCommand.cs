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
/// A guest starts paying their part of the table's bill. The server works out the amount; the
/// phone sends what it showed as <see cref="ExpectedAmount"/>, and a mismatch is refused, so
/// nobody is charged a figure they did not see.
/// </summary>
/// <remarks>
/// Not an <see cref="ICommand{TResponse}"/>: the part is reserved in one transaction and the
/// Stripe intent opened after it commits, so no guest waits on Stripe while holding the bill.
/// </remarks>
public record StartBillPaymentCommand(
    Guid TableId,
    BillSplitMode Mode,
    int? SplitParts,
    IReadOnlyList<Guid>? OrderItemIds,
    decimal TipAmount,
    decimal ExpectedAmount,
    PaymentMethod Method) : IRequest<BillPaymentStartedDto>;

public sealed class StartBillPaymentCommandValidator : AbstractValidator<StartBillPaymentCommand>
{
    // Generous for a tip, but keeps a typo from charging a fortune.
    public const decimal MaxTip = 500m;

    public StartBillPaymentCommandValidator()
    {
        RuleFor(x => x.TableId).NotEmpty();
        RuleFor(x => x.Mode).IsInEnum();
        RuleFor(x => x.TipAmount).InclusiveBetween(0, MaxTip)
            .Must(t => decimal.Round(t, 2) == t).WithMessage("The tip is in whole cents.");
        RuleFor(x => x.ExpectedAmount).GreaterThan(0);
        RuleFor(x => x.Method).Must(m => m is PaymentMethod.Card or PaymentMethod.ApplePay or PaymentMethod.GooglePay)
            .WithMessage("Guests pay by card, Apple Pay or Google Pay.");
        RuleFor(x => x.SplitParts).NotNull().InclusiveBetween(TableBill.MinParts, TableBill.MaxParts)
            .When(x => x.Mode == BillSplitMode.Equal);
        RuleFor(x => x.OrderItemIds).NotEmpty().When(x => x.Mode == BillSplitMode.Items);
    }
}

public sealed class StartBillPaymentCommandHandler
    : IRequestHandler<StartBillPaymentCommand, BillPaymentStartedDto>
{
    private readonly ITableRepository _tables;
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly IRestaurantRepository _restaurants;
    private readonly IStripeGateway _stripe;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IQrSessionContext _session;
    private readonly IBillNotifier _notifier;

    public StartBillPaymentCommandHandler(
        ITableRepository tables,
        IOrderRepository orders,
        IPaymentRepository payments,
        IRestaurantRepository restaurants,
        IStripeGateway stripe,
        IUnitOfWork unitOfWork,
        IQrSessionContext session,
        IBillNotifier notifier)
    {
        _tables = tables;
        _orders = orders;
        _payments = payments;
        _restaurants = restaurants;
        _stripe = stripe;
        _unitOfWork = unitOfWork;
        _session = session;
        _notifier = notifier;
    }

    public async Task<BillPaymentStartedDto> Handle(StartBillPaymentCommand request, CancellationToken cancellationToken)
    {
        var table = await _tables.GetByIdAsync(request.TableId, cancellationToken);
        if (table is null || !_session.CanAccessTable(table.Id))
            throw new NotFoundException(nameof(Table), request.TableId);

        var restaurant = await _restaurants.GetByIdPublicAsync(table.RestaurantId, cancellationToken)
            ?? throw new NotFoundException(nameof(Restaurant), table.RestaurantId);

        var payment = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await _payments.LockBillAsync(table.Id, ct);
            var bill = await TableBillLoader.LoadAsync(_orders, _payments, table.TenantId, table.Id, ct);
            var quote = bill.Quote(request.Mode, request.SplitParts, request.OrderItemIds);

            if (quote.Amount != request.ExpectedAmount)
                throw new BusinessRuleException(
                    $"Your part is now {quote.Amount:F2}, not {request.ExpectedAmount:F2}.", TableBill.Codes.AmountChanged);

            var reserved = Payment.CreateForTableBill(
                table.TenantId,
                table.Id,
                bill.Orders.Select(o => o.Id).ToList(),
                request.Mode,
                new Money(quote.Amount, bill.Currency),
                new Money(request.TipAmount, bill.Currency),
                request.Method,
                "Stripe",
                quote.SplitParts,
                quote.OrderItemIds);
            await _payments.AddAsync(reserved, ct);
            return reserved;
        }, cancellationToken);

        StripeIntentResult intent;
        try
        {
            intent = await _stripe.CreatePaymentIntentAsync(
                ToCents(payment.ChargedAmount.Amount),
                payment.ChargedAmount.Currency.ToLowerInvariant(),
                restaurant.StripeAccountId,
                payment.Id,
                table.Id,
                cancellationToken);
        }
        catch
        {
            // Without an intent nobody can pay this part: give it back to the table.
            payment.Cancel();
            _notifier.BillChanged(table.Id);
            await _unitOfWork.SaveChangesAsync(CancellationToken.None);
            throw;
        }

        payment.AttachProviderPayment(intent.PaymentIntentId);
        _notifier.BillChanged(table.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new BillPaymentStartedDto(
            payment.Id,
            intent.ClientSecret,
            payment.Amount.Amount,
            payment.TipAmount.Amount,
            payment.ChargedAmount.Amount,
            payment.Amount.Currency);
    }

    private static long ToCents(decimal amount) => (long)decimal.Round(amount * 100, 0, MidpointRounding.AwayFromZero);
}
