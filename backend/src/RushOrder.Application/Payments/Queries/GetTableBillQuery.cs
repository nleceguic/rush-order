using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Payments.Bill;
using RushOrder.Application.Payments.DTOs;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Payments.Queries;

public record GetTableBillQuery(Guid TableId) : IQuery<TableBillDto>;

public sealed class GetTableBillQueryHandler : IRequestHandler<GetTableBillQuery, TableBillDto>
{
    private readonly ITableRepository _tables;
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly IQrSessionContext _session;

    public GetTableBillQueryHandler(
        ITableRepository tables,
        IOrderRepository orders,
        IPaymentRepository payments,
        IQrSessionContext session)
    {
        _tables = tables;
        _orders = orders;
        _payments = payments;
        _session = session;
    }

    public async Task<TableBillDto> Handle(GetTableBillQuery request, CancellationToken cancellationToken)
    {
        var table = await _tables.GetByIdAsync(request.TableId, cancellationToken);
        if (table is null || !_session.CanAccessTable(table.Id))
            throw new NotFoundException(nameof(Table), request.TableId);

        var bill = await TableBillLoader.LoadAsync(_orders, _payments, table.TenantId, table.Id, cancellationToken);
        return ToDto(table, bill);
    }

    public static TableBillDto ToDto(Table table, TableBill bill) => new(
        table.Id,
        table.Name,
        bill.Orders.Count,
        bill.Currency,
        bill.Total,
        bill.Paid,
        bill.Reserved,
        bill.Remaining,
        bill.IsSettled,
        bill.LockedMode?.ToString(),
        bill.SplitParts,
        bill.EqualSharesTaken,
        bill.Lines.Select(l => new BillLineDto(
            l.OrderItemId, l.OrderId, l.Name, l.Quantity, l.Modifiers, l.LineTotal, l.State.ToString())).ToList(),
        bill.Orders.Sum(o => o.TaxAmount.Amount),
        bill.Orders.Select(o => o.TaxRate).Distinct().ToList() is [var rate] ? rate : null);
}
