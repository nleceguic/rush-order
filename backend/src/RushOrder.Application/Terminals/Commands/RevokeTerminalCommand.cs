using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals.DTOs;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Terminals.Commands;

public sealed record RevokeTerminalCommand(Guid TerminalId) : ICommand<TerminalDto>;

public sealed class RevokeTerminalCommandHandler : IRequestHandler<RevokeTerminalCommand, TerminalDto>
{
    private readonly ICurrentUserService _currentUser;
    private readonly ITerminalRepository _terminals;
    private readonly IUnitOfWork _unitOfWork;

    public RevokeTerminalCommandHandler(
        ICurrentUserService currentUser,
        ITerminalRepository terminals,
        IUnitOfWork unitOfWork)
    {
        _currentUser = currentUser;
        _terminals = terminals;
        _unitOfWork = unitOfWork;
    }

    public async Task<TerminalDto> Handle(RevokeTerminalCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("Revoking a terminal requires a signed-in user.");

        var terminal = await _terminals.GetByIdAsync(request.TerminalId, cancellationToken)
            ?? throw new NotFoundException(nameof(Terminal), request.TerminalId);

        if (terminal.IsRevoked)
            throw new BusinessRuleException("The terminal is already revoked.");

        terminal.Revoke(userId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return TerminalDto.From(terminal);
    }
}
