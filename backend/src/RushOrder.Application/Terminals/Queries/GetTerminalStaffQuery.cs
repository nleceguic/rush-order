using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals.DTOs;

namespace RushOrder.Application.Terminals.Queries;

/// <summary>The staff a paired terminal offers on its sign-in screen.</summary>
public sealed record GetTerminalStaffQuery(string TerminalToken) : IRequest<IReadOnlyList<TerminalStaffMemberDto>>;

public sealed class GetTerminalStaffQueryHandler
    : IRequestHandler<GetTerminalStaffQuery, IReadOnlyList<TerminalStaffMemberDto>>
{
    private readonly ITerminalResolver _resolver;
    private readonly ICurrentTenantService _tenant;
    private readonly IUserRepository _users;

    public GetTerminalStaffQueryHandler(ITerminalResolver resolver, ICurrentTenantService tenant, IUserRepository users)
    {
        _resolver = resolver;
        _tenant = tenant;
        _users = users;
    }

    public async Task<IReadOnlyList<TerminalStaffMemberDto>> Handle(
        GetTerminalStaffQuery request,
        CancellationToken cancellationToken)
    {
        var terminal = await TerminalBinding.ResolveAndBindAsync(request.TerminalToken, _resolver, _tenant, cancellationToken);

        return (await _users.GetActiveWithPinByRestaurantAsync(terminal.RestaurantId, cancellationToken))
            .OrderBy(u => u.FirstName, StringComparer.CurrentCulture)
            .Select(TerminalStaffMemberDto.From)
            .ToList();
    }
}
