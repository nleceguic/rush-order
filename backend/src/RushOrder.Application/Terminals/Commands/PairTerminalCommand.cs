using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals.DTOs;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Terminals.Commands;

public sealed record PairTerminalCommand(Guid RestaurantId, string Name) : ICommand<PairedTerminalDto>;

public sealed class PairTerminalCommandValidator : AbstractValidator<PairTerminalCommand>
{
    public PairTerminalCommandValidator()
    {
        RuleFor(x => x.RestaurantId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Terminal.MaxNameLength);
    }
}

public sealed class PairTerminalCommandHandler : IRequestHandler<PairTerminalCommand, PairedTerminalDto>
{
    private readonly ICurrentTenantService _tenant;
    private readonly ICurrentUserService _currentUser;
    private readonly IRestaurantRepository _restaurants;
    private readonly ITerminalRepository _terminals;
    private readonly IUnitOfWork _unitOfWork;

    public PairTerminalCommandHandler(
        ICurrentTenantService tenant,
        ICurrentUserService currentUser,
        IRestaurantRepository restaurants,
        ITerminalRepository terminals,
        IUnitOfWork unitOfWork)
    {
        _tenant = tenant;
        _currentUser = currentUser;
        _restaurants = restaurants;
        _terminals = terminals;
        _unitOfWork = unitOfWork;
    }

    public async Task<PairedTerminalDto> Handle(PairTerminalCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId
            ?? throw new UnauthorizedAccessException("Pairing a terminal requires a tenant.");
        var userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("Pairing a terminal requires a signed-in user.");

        _ = await _restaurants.GetByIdAsync(request.RestaurantId, cancellationToken)
            ?? throw new NotFoundException(nameof(Restaurant), request.RestaurantId);

        var rawToken = TerminalToken.Generate();
        var terminal = Terminal.Pair(tenantId, request.RestaurantId, request.Name, Terminal.HashToken(rawToken), userId);

        await _terminals.AddAsync(terminal, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new PairedTerminalDto(TerminalDto.From(terminal), rawToken);
    }
}
