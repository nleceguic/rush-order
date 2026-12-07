using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Customers.Accounts;

public record LoginCustomerCommand(
    Guid RestaurantId,
    string Email,
    string Password,
    string? IpAddress = null) : ICommand<CustomerAuthResult>;

public sealed class LoginCustomerCommandValidator : AbstractValidator<LoginCustomerCommand>
{
    public LoginCustomerCommandValidator()
    {
        RuleFor(x => x.RestaurantId).NotEmpty();
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public sealed class LoginCustomerCommandHandler : IRequestHandler<LoginCustomerCommand, CustomerAuthResult>
{
    private const string InvalidCredentials = "Invalid email or password.";

    private readonly IRestaurantRepository _restaurantRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly CustomerSessionIssuer _sessionIssuer;
    private readonly IUnitOfWork _unitOfWork;

    public LoginCustomerCommandHandler(
        IRestaurantRepository restaurantRepository,
        ICustomerRepository customerRepository,
        IPasswordHasher passwordHasher,
        CustomerSessionIssuer sessionIssuer,
        IUnitOfWork unitOfWork)
    {
        _restaurantRepository = restaurantRepository;
        _customerRepository = customerRepository;
        _passwordHasher = passwordHasher;
        _sessionIssuer = sessionIssuer;
        _unitOfWork = unitOfWork;
    }

    public async Task<CustomerAuthResult> Handle(LoginCustomerCommand request, CancellationToken cancellationToken)
    {
        var restaurant = await _restaurantRepository.GetByIdPublicAsync(request.RestaurantId, cancellationToken);
        if (restaurant is null || !restaurant.IsActive)
            throw new NotFoundException(nameof(Restaurant), request.RestaurantId);

        var customer = await _customerRepository.GetAccountByEmailAsync(
            restaurant.TenantId, request.Email, cancellationToken);

        // Same message for an unknown email and a wrong password, so the endpoint
        // does not reveal which emails have an account.
        if (customer?.PasswordHash is null || !_passwordHasher.Verify(request.Password, customer.PasswordHash))
            throw new BusinessRuleException(InvalidCredentials);

        var tokens = await _sessionIssuer.IssueAsync(customer, request.IpAddress, familyId: null, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new CustomerAuthResult(tokens.AccessToken, tokens.RefreshToken, tokens.AccessTokenExpiry,
            CustomerProfileDto.From(customer));
    }
}
