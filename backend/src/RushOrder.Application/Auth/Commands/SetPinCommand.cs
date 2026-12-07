using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Auth.Commands;

/// <summary>Sets the PIN of the signed-in user.</summary>
public sealed record SetOwnPinCommand(string Pin) : ICommand<Unit>;

/// <summary>An owner or manager sets the PIN of someone in their tenant, e.g. after they forget it.</summary>
public sealed record ResetStaffPinCommand(Guid UserId, string Pin) : ICommand<Unit>;

public sealed class SetOwnPinCommandValidator : AbstractValidator<SetOwnPinCommand>
{
    public SetOwnPinCommandValidator() => RuleFor(x => x.Pin).ValidPin();
}

public sealed class ResetStaffPinCommandValidator : AbstractValidator<ResetStaffPinCommand>
{
    public ResetStaffPinCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Pin).ValidPin();
    }
}

public sealed class SetPinCommandHandler :
    IRequestHandler<SetOwnPinCommand, Unit>,
    IRequestHandler<ResetStaffPinCommand, Unit>
{
    private readonly ICurrentUserService _currentUser;
    private readonly IUserRepository _users;
    private readonly IPasswordHasher _hasher;
    private readonly IUnitOfWork _unitOfWork;

    public SetPinCommandHandler(
        ICurrentUserService currentUser,
        IUserRepository users,
        IPasswordHasher hasher,
        IUnitOfWork unitOfWork)
    {
        _currentUser = currentUser;
        _users = users;
        _hasher = hasher;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(SetOwnPinCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("Setting a PIN requires a signed-in user.");
        await SetAsync(userId, request.Pin, cancellationToken);
        return Unit.Value;
    }

    public async Task<Unit> Handle(ResetStaffPinCommand request, CancellationToken cancellationToken)
    {
        var target = await _users.GetByIdAsync(request.UserId, cancellationToken)
            ?? throw new NotFoundException(nameof(User), request.UserId);

        // A PIN signs in as its owner on any terminal, so resetting one is acting as that user:
        // a manager must not be able to take over the owner's account that way.
        if (_currentUser.Role != nameof(UserRole.Owner) && target.Role is UserRole.Owner or UserRole.Admin)
            throw new ForbiddenAccessException("Only an owner can reset an owner's PIN.");

        await SetAsync(target, request.Pin, cancellationToken);
        return Unit.Value;
    }

    private async Task SetAsync(Guid userId, string pin, CancellationToken cancellationToken)
    {
        var user = await _users.GetByIdAsync(userId, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);
        await SetAsync(user, pin, cancellationToken);
    }

    private async Task SetAsync(User user, string pin, CancellationToken cancellationToken)
    {
        PinPolicy.EnsureValid(pin);
        user.SetPinHash(_hasher.Hash(pin));
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
