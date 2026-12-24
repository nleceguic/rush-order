using FluentValidation;
using MediatR;
using RushOrder.Application.Auth.DTOs;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Auth.Commands;

public sealed record PinLoginCommand(
    string TerminalToken,
    Guid UserId,
    string Pin,
    string? IpAddress = null) : ICommand<LoginResult>;

public sealed class PinLoginCommandValidator : AbstractValidator<PinLoginCommand>
{
    public PinLoginCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Pin).ValidPin();
    }
}

public sealed class PinLoginCommandHandler : IRequestHandler<PinLoginCommand, LoginResult>
{
    public const string InvalidPinMessage = "Invalid PIN.";
    /// <summary>Sent with the lockout, so clients tell it from a wrong PIN without reading the text.</summary>
    public const string LockedOutCode = "auth.pin_locked";

    public const string LockedOutMessage = "Too many failed attempts. Try again in a few minutes.";

    // Verified against when the user cannot sign in at all, so a wrong user id costs as much
    // time as a wrong PIN and the response time does not tell them apart.
    private static string? _decoyHash;

    private readonly ITerminalResolver _resolver;
    private readonly ICurrentTenantService _tenant;
    private readonly ITerminalRepository _terminals;
    private readonly IUserRepository _users;
    private readonly IPasswordHasher _hasher;
    private readonly IPinAttemptTracker _attempts;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IUnitOfWork _unitOfWork;

    public PinLoginCommandHandler(
        ITerminalResolver resolver,
        ICurrentTenantService tenant,
        ITerminalRepository terminals,
        IUserRepository users,
        IPasswordHasher hasher,
        IPinAttemptTracker attempts,
        IJwtTokenService jwtTokenService,
        IRefreshTokenRepository refreshTokens,
        IUnitOfWork unitOfWork)
    {
        _resolver = resolver;
        _tenant = tenant;
        _terminals = terminals;
        _users = users;
        _hasher = hasher;
        _attempts = attempts;
        _jwtTokenService = jwtTokenService;
        _refreshTokens = refreshTokens;
        _unitOfWork = unitOfWork;
    }

    public async Task<LoginResult> Handle(PinLoginCommand request, CancellationToken cancellationToken)
    {
        var reference = await TerminalBinding.ResolveAndBindAsync(request.TerminalToken, _resolver, _tenant, cancellationToken);

        if (await _attempts.IsLockedOutAsync(reference.TerminalId, request.UserId, cancellationToken))
            throw new BusinessRuleException(LockedOutMessage, LockedOutCode);

        var user = await _users.GetByIdAsync(request.UserId, cancellationToken);
        var canSignIn = user is { IsActive: true, PinHash: not null }
            && user.RestaurantIds.Contains(reference.RestaurantId);

        var pinMatches = canSignIn
            ? _hasher.Verify(request.Pin, user!.PinHash!)
            : _hasher.Verify(request.Pin, _decoyHash ??= _hasher.Hash("decoy-pin"));

        if (!canSignIn || !pinMatches)
        {
            var lockedOut = await _attempts.RecordFailureAsync(reference.TerminalId, request.UserId, cancellationToken);
            throw lockedOut
                ? new BusinessRuleException(LockedOutMessage, LockedOutCode)
                : new BusinessRuleException(InvalidPinMessage);
        }

        await _attempts.ResetAsync(reference.TerminalId, request.UserId, cancellationToken);

        var terminal = await _terminals.GetByIdAsync(reference.TerminalId, cancellationToken)
            ?? throw new NotFoundException(nameof(Terminal), reference.TerminalId);
        terminal.RecordUse();
        user!.RecordLogin();

        var result = await StaffSession.IssueAsync(
            user, request.IpAddress, _jwtTokenService, _refreshTokens, cancellationToken, terminal.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return result;
    }
}
