using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Customers.Accounts;

public record RefreshCustomerTokenCommand(string RawRefreshToken, string? IpAddress = null)
    : ICommand<CustomerTokenPair>;

public sealed class RefreshCustomerTokenCommandValidator : AbstractValidator<RefreshCustomerTokenCommand>
{
    public RefreshCustomerTokenCommandValidator() => RuleFor(x => x.RawRefreshToken).NotEmpty();
}

public sealed class RefreshCustomerTokenCommandHandler : IRequestHandler<RefreshCustomerTokenCommand, CustomerTokenPair>
{
    private const string InvalidToken = "Invalid refresh token.";

    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly CustomerSessionIssuer _sessionIssuer;
    private readonly IUnitOfWork _unitOfWork;

    public RefreshCustomerTokenCommandHandler(
        IRefreshTokenRepository refreshTokenRepository,
        ICustomerRepository customerRepository,
        CustomerSessionIssuer sessionIssuer,
        IUnitOfWork unitOfWork)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _customerRepository = customerRepository;
        _sessionIssuer = sessionIssuer;
        _unitOfWork = unitOfWork;
    }

    public async Task<CustomerTokenPair> Handle(RefreshCustomerTokenCommand request, CancellationToken cancellationToken)
    {
        var existing = await _refreshTokenRepository.GetByTokenHashAsync(
            RefreshToken.HashToken(request.RawRefreshToken), cancellationToken);

        if (existing is null || existing.Subject != TokenSubject.Customer)
            throw new BusinessRuleException(InvalidToken);

        if (existing.IsRevoked)
        {
            // A rotated token used again means it was copied: end every session of the family.
            foreach (var token in await _refreshTokenRepository.GetActiveFamilyAsync(existing.FamilyId, cancellationToken))
                token.Revoke();
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            throw new BusinessRuleException("Refresh token reuse detected. All sessions have been revoked.");
        }

        if (existing.IsExpired)
            throw new BusinessRuleException("Refresh token has expired.");

        var customer = await _customerRepository.GetByIdPublicAsync(existing.UserId, cancellationToken);
        if (customer is null || !customer.HasAccount)
            throw new BusinessRuleException(InvalidToken);

        var tokens = await _sessionIssuer.IssueAsync(customer, request.IpAddress, existing.FamilyId, cancellationToken);
        existing.Revoke(replacedByTokenHash: RefreshToken.HashToken(tokens.RefreshToken));
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return tokens;
    }
}
