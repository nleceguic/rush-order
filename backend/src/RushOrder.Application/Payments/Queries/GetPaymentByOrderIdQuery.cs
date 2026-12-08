using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Payments.DTOs;

namespace RushOrder.Application.Payments.Queries;

public record GetPaymentByOrderIdQuery(Guid OrderId) : IQuery<PaymentDto?>;

public sealed class GetPaymentByOrderIdQueryHandler
    : IRequestHandler<GetPaymentByOrderIdQuery, PaymentDto?>
{
    private readonly IPaymentRepository _paymentRepository;

    public GetPaymentByOrderIdQueryHandler(IPaymentRepository paymentRepository)
        => _paymentRepository = paymentRepository;

    public async Task<PaymentDto?> Handle(
        GetPaymentByOrderIdQuery request,
        CancellationToken cancellationToken)
    {
        var payment = await _paymentRepository.GetByOrderIdAsync(request.OrderId, cancellationToken);
        return payment is null ? null : PaymentDto.From(payment);
    }
}
