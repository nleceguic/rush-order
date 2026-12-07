using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.TableServiceRequests.DTOs;

namespace RushOrder.Application.TableServiceRequests.Queries;

/// <summary>
/// Requests nobody has resolved yet, oldest first. Acknowledged ones stay in the list: someone
/// is on their way, but the table is still waiting.
/// </summary>
public record GetOpenTableServiceRequestsQuery(Guid RestaurantId) : IQuery<IReadOnlyList<TableServiceRequestDto>>;

public sealed class GetOpenTableServiceRequestsQueryValidator : AbstractValidator<GetOpenTableServiceRequestsQuery>
{
    public GetOpenTableServiceRequestsQueryValidator()
        => RuleFor(x => x.RestaurantId).NotEmpty();
}

public sealed class GetOpenTableServiceRequestsQueryHandler
    : IRequestHandler<GetOpenTableServiceRequestsQuery, IReadOnlyList<TableServiceRequestDto>>
{
    private readonly ITableServiceRequestRepository _requests;
    private readonly ITableRepository _tables;

    public GetOpenTableServiceRequestsQueryHandler(
        ITableServiceRequestRepository requests,
        ITableRepository tables)
    {
        _requests = requests;
        _tables = tables;
    }

    public async Task<IReadOnlyList<TableServiceRequestDto>> Handle(
        GetOpenTableServiceRequestsQuery request,
        CancellationToken cancellationToken)
    {
        var open = await _requests.GetOpenByRestaurantAsync(request.RestaurantId, cancellationToken);
        if (open.Count == 0) return [];

        var tableNames = (await _tables.GetByIdsAsync(open.Select(r => r.TableId).Distinct(), cancellationToken))
            .ToDictionary(t => t.Id, t => t.Name);

        return open
            .Select(r => TableServiceRequestDto.From(r, tableNames.GetValueOrDefault(r.TableId, string.Empty)))
            .ToList();
    }
}
