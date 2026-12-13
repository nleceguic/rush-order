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
    private readonly IDemoMode _demo;

    public RevokeTerminalCommandHandler(
        ICurrentUserService currentUser,
        ITerminalRepository terminals,
        IUnitOfWork unitOfWork,
        IDemoMode demo)
    {
        _currentUser = currentUser;
        _terminals = terminals;
        _unitOfWork = unitOfWork;
        _demo = demo;
    }

    public async Task<TerminalDto> Handle(RevokeTerminalCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("Revoking a terminal requires a signed-in user.");

        var terminal = await _terminals.GetByIdAsync(request.TerminalId, cancellationToken)
            ?? throw new NotFoundException(nameof(Terminal), request.TerminalId);

        // Anyone with a release installer signs in to the demo as its owner. Revoking the terminal
        // those installers use would lock every copy out, and the API refuses to start on a revoked
        // demo token; the maintainer replaces it through the configuration instead.
        if (_demo.Enabled && terminal.TenantId == _demo.TenantId)
            throw new ForbiddenAccessException("Terminals cannot be revoked in the public demo.");

        if (terminal.IsRevoked)
            throw new BusinessRuleException("The terminal is already revoked.");

        terminal.Revoke(userId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return TerminalDto.From(terminal);
    }
}
