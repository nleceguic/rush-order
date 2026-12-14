using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Orders.Queries;
using RushOrder.Application.Tables.DTOs;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Tables.Queries;

public record GetTableSummaryQuery(Guid TableId) : IQuery<TableSummaryDto>;

public sealed class GetTableSummaryQueryValidator : AbstractValidator<GetTableSummaryQuery>
{
    public GetTableSummaryQueryValidator() => RuleFor(x => x.TableId).NotEmpty();
}

public sealed class GetTableSummaryQueryHandler : IRequestHandler<GetTableSummaryQuery, TableSummaryDto>
{
    private readonly ITableRepository _tables;
    private readonly IOrderRepository _orders;
    private readonly IUserRepository _users;
    private readonly IRestaurantRepository _restaurants;
    private readonly ITableServiceRequestRepository _requests;

    public GetTableSummaryQueryHandler(
        ITableRepository tables,
        IOrderRepository orders,
        IUserRepository users,
        IRestaurantRepository restaurants,
        ITableServiceRequestRepository requests)
    {
        _tables = tables;
        _orders = orders;
        _users = users;
        _restaurants = restaurants;
        _requests = requests;
    }

    public async Task<TableSummaryDto> Handle(GetTableSummaryQuery request, CancellationToken cancellationToken)
    {
        var table = await _tables.GetByIdAsync(request.TableId, cancellationToken)
            ?? throw new NotFoundException(nameof(Table), request.TableId);

        // Paid orders the kitchen still owes stay on the table until they are served.
        var orders = (await _orders.GetOpenByTableAsync(table.Id, cancellationToken)).ToList();

        // The waiter who opened the table, or else whoever took its latest round.
        var waiterId = table.WaiterId ?? orders.LastOrDefault(o => o.WaiterId.HasValue)?.WaiterId;
        var waiter = waiterId is { } id ? await _users.GetByIdAsync(id, cancellationToken) : null;

        var billRequest = await _requests.GetOpenByTableAsync(
            table.TenantId, table.Id, TableServiceRequestType.RequestBill, cancellationToken);

        var currency = orders.FirstOrDefault()?.Total.Currency
            ?? (await _restaurants.GetByIdAsync(table.RestaurantId, cancellationToken))?.Currency
            ?? "EUR";

        return new TableSummaryDto(
            table.Id,
            table.Name,
            table.Capacity,
            table.Zone,
            table.Status.ToString(),
            table.GuestCount,
            table.OccupiedSince,
            waiter?.FullName,
            billRequest is not null,
            orders.Select(GetActiveOrdersByTableQueryHandler.ToDto).ToList(),
            orders.Where(o => !o.IsPaid).Sum(o => o.Total.Amount),
            currency);
    }
}
