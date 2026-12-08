using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.TableServiceRequests.DTOs;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.TableServiceRequests.Queries;

/// <summary>
/// The requests a table is still waiting on, so a guest who reloads or reconnects sees whether
/// the waiter was already called and whether someone has seen it.
/// </summary>
public record GetOpenTableServiceRequestsForTableQuery(Guid TableId) : IQuery<IReadOnlyList<TableServiceRequestDto>>;

public sealed class GetOpenTableServiceRequestsForTableQueryHandler
    : IRequestHandler<GetOpenTableServiceRequestsForTableQuery, IReadOnlyList<TableServiceRequestDto>>
{
    private readonly ITableServiceRequestRepository _requests;
    private readonly ITableRepository _tables;
    private readonly ICurrentTenantService _tenantService;
    private readonly IQrSessionContext _session;

    public GetOpenTableServiceRequestsForTableQueryHandler(
        ITableServiceRequestRepository requests,
        ITableRepository tables,
        ICurrentTenantService tenantService,
        IQrSessionContext session)
    {
        _requests = requests;
        _tables = tables;
        _tenantService = tenantService;
        _session = session;
    }

    public async Task<IReadOnlyList<TableServiceRequestDto>> Handle(
        GetOpenTableServiceRequestsForTableQuery request,
        CancellationToken cancellationToken)
    {
        var tenantId = _tenantService.TenantId;
        // Answer like an unknown table, as reading another table's orders does.
        if (tenantId is null || !_session.CanAccessTable(request.TableId))
            throw new NotFoundException(nameof(Table), request.TableId);

        var table = await _tables.GetByIdPublicAsync(request.TableId, cancellationToken);
        if (table is null || table.TenantId != tenantId)
            throw new NotFoundException(nameof(Table), request.TableId);

        var open = new List<TableServiceRequestDto>();
        foreach (var type in Enum.GetValues<TableServiceRequestType>())
        {
            var found = await _requests.GetOpenByTableAsync(tenantId.Value, table.Id, type, cancellationToken);
            if (found is not null) open.Add(TableServiceRequestDto.From(found, table.Name));
        }

        return open.OrderBy(r => r.CreatedAt).ToList();
    }
}
