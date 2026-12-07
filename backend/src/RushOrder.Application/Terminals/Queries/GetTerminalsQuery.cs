using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals.DTOs;

namespace RushOrder.Application.Terminals.Queries;

public sealed record GetTerminalsQuery(Guid RestaurantId) : IRequest<IReadOnlyList<TerminalDto>>;

public sealed class GetTerminalsQueryHandler : IRequestHandler<GetTerminalsQuery, IReadOnlyList<TerminalDto>>
{
    private readonly ITerminalRepository _terminals;

    public GetTerminalsQueryHandler(ITerminalRepository terminals) => _terminals = terminals;

    public async Task<IReadOnlyList<TerminalDto>> Handle(GetTerminalsQuery request, CancellationToken cancellationToken)
        => (await _terminals.GetByRestaurantAsync(request.RestaurantId, cancellationToken))
            .Select(TerminalDto.From)
            .ToList();
}
