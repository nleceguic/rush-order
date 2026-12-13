using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals.DTOs;

namespace RushOrder.Application.Terminals.Queries;

/// <summary>
/// Who a terminal token belongs to. A device given its token in advance, rather than through
/// pairing, needs the names pairing would have returned.
/// </summary>
public sealed record GetTerminalInfoQuery(string TerminalToken) : IRequest<TerminalInfoDto>;

public sealed class GetTerminalInfoQueryHandler : IRequestHandler<GetTerminalInfoQuery, TerminalInfoDto>
{
    private readonly ITerminalResolver _resolver;
    private readonly ICurrentTenantService _tenant;
    private readonly ITerminalRepository _terminals;
    private readonly IRestaurantRepository _restaurants;

    public GetTerminalInfoQueryHandler(
        ITerminalResolver resolver,
        ICurrentTenantService tenant,
        ITerminalRepository terminals,
        IRestaurantRepository restaurants)
    {
        _resolver = resolver;
        _tenant = tenant;
        _terminals = terminals;
        _restaurants = restaurants;
    }

    public async Task<TerminalInfoDto> Handle(GetTerminalInfoQuery request, CancellationToken cancellationToken)
    {
        var reference = await TerminalBinding.ResolveAndBindAsync(request.TerminalToken, _resolver, _tenant, cancellationToken);

        var terminal = await _terminals.GetByIdAsync(reference.TerminalId, cancellationToken)
            ?? throw new NotFoundException("Terminal", reference.TerminalId);
        var restaurant = await _restaurants.GetByIdAsync(reference.RestaurantId, cancellationToken)
            ?? throw new NotFoundException("Restaurant", reference.RestaurantId);

        return new TerminalInfoDto(terminal.Id, terminal.Name, restaurant.Id, restaurant.Name);
    }
}
