using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals.DTOs;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Terminals.Commands;

public sealed record RenameTerminalCommand(Guid TerminalId, string Name) : ICommand<TerminalDto>;

public sealed class RenameTerminalCommandValidator : AbstractValidator<RenameTerminalCommand>
{
    public RenameTerminalCommandValidator()
    {
        RuleFor(x => x.TerminalId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Terminal.MaxNameLength);
    }
}

public sealed class RenameTerminalCommandHandler : IRequestHandler<RenameTerminalCommand, TerminalDto>
{
    private readonly ITerminalRepository _terminals;
    private readonly IUnitOfWork _unitOfWork;

    public RenameTerminalCommandHandler(ITerminalRepository terminals, IUnitOfWork unitOfWork)
    {
        _terminals = terminals;
        _unitOfWork = unitOfWork;
    }

    public async Task<TerminalDto> Handle(RenameTerminalCommand request, CancellationToken cancellationToken)
    {
        var terminal = await _terminals.GetByIdAsync(request.TerminalId, cancellationToken)
            ?? throw new NotFoundException(nameof(Terminal), request.TerminalId);
        if (terminal.IsRevoked) throw new BusinessRuleException("The terminal is revoked.");

        terminal.Rename(request.Name);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return TerminalDto.From(terminal);
    }
}
