using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Auth.Commands;

public record ForgotPasswordCommand(string Email) : ICommand<Unit>;

public sealed class ForgotPasswordCommandValidator : AbstractValidator<ForgotPasswordCommand>
{
    public ForgotPasswordCommandValidator() => RuleFor(x => x.Email).NotEmpty().EmailAddress();
}

public sealed class ForgotPasswordCommandHandler : IRequestHandler<ForgotPasswordCommand, Unit>
{
    private readonly IUserRepository _userRepository;
    private readonly IAuthCacheService _authCacheService;
    private readonly INotificationService _notificationService;
    private readonly IDemoMode _demo;
    private readonly ILogger<ForgotPasswordCommandHandler> _logger;

    public ForgotPasswordCommandHandler(
        IUserRepository userRepository,
        IAuthCacheService authCacheService,
        INotificationService notificationService,
        IDemoMode demo,
        ILogger<ForgotPasswordCommandHandler> logger)
    {
        _userRepository = userRepository;
        _authCacheService = authCacheService;
        _notificationService = notificationService;
        _demo = demo;
        _logger = logger;
    }

    public async Task<Unit> Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetActiveByEmailAsync(request.Email, cancellationToken);
        if (user is null) return Unit.Value; // Don't leak whether email exists

        // The demo staff's addresses are made up, on a domain that belongs to someone else: whoever
        // reads that mail could change the password every visitor shares.
        if (_demo.Enabled && user.TenantId == _demo.TenantId) return Unit.Value;

        var rawToken = await _authCacheService.StorePasswordResetAsync(user.Id, cancellationToken);
        try
        {
            await _notificationService.SendPasswordResetAsync(user.Email.Value, rawToken, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Failing here and not for an unknown address would tell the caller which accounts exist.
            _logger.LogError(ex, "The password reset email for user {UserId} could not be sent.", user.Id);
        }

        return Unit.Value;
    }
}
