using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Payments.DTOs;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Payments.Queries;

/// <summary>The phone asks here whether its payment went through; Stripe's word on the phone is not enough.</summary>
public record GetBillPaymentQuery(Guid PaymentId) : IQuery<BillPaymentDto>;

public sealed class GetBillPaymentQueryHandler : IRequestHandler<GetBillPaymentQuery, BillPaymentDto>
{
    private readonly IPaymentRepository _payments;
    private readonly IQrSessionContext _session;

    public GetBillPaymentQueryHandler(IPaymentRepository payments, IQrSessionContext session)
    {
        _payments = payments;
        _session = session;
    }

    public async Task<BillPaymentDto> Handle(GetBillPaymentQuery request, CancellationToken cancellationToken)
    {
        var payment = await _payments.GetByIdAsync(request.PaymentId, cancellationToken);
        if (payment?.TableId is not { } tableId || !_session.CanAccessTable(tableId))
            throw new NotFoundException(nameof(Payment), request.PaymentId);

        return BillPaymentDto.From(payment);
    }
}
