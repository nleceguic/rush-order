using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Customers.Accounts;

// The customer signs up from a restaurant's QR page, so the restaurant decides the
// tenant: an account belongs to that restaurant group, like its points do.
public record RegisterCustomerCommand(
    Guid RestaurantId,
    string FullName,
    string Email,
    string Password,
    string DeviceFingerprint,
    string? IpAddress = null) : ICommand<CustomerAuthResult>;

public sealed class RegisterCustomerCommandValidator : AbstractValidator<RegisterCustomerCommand>
{
    public RegisterCustomerCommandValidator()
    {
        RuleFor(x => x.RestaurantId).NotEmpty();
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(200);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(128);
        RuleFor(x => x.DeviceFingerprint).NotEmpty().MaximumLength(100);
    }
}

public sealed class RegisterCustomerCommandHandler : IRequestHandler<RegisterCustomerCommand, CustomerAuthResult>
{
    private readonly IRestaurantRepository _restaurantRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly CustomerSessionIssuer _sessionIssuer;
    private readonly IUnitOfWork _unitOfWork;

    public RegisterCustomerCommandHandler(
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

    public async Task<CustomerAuthResult> Handle(RegisterCustomerCommand request, CancellationToken cancellationToken)
    {
        var restaurant = await _restaurantRepository.GetByIdPublicAsync(request.RestaurantId, cancellationToken);
        if (restaurant is null || !restaurant.IsActive)
            throw new NotFoundException(nameof(Restaurant), request.RestaurantId);

        var tenantId = restaurant.TenantId;

        if (await _customerRepository.GetAccountByEmailAsync(tenantId, request.Email, cancellationToken) is not null)
            throw new BusinessRuleException("An account with this email already exists.");

        // A guest who already ordered from this device keeps what it gathered.
        var customer = await _customerRepository.GetByDeviceFingerprintInTenantAsync(
            tenantId, request.DeviceFingerprint, cancellationToken);
        var isNew = customer is null || customer.HasAccount;
        if (isNew)
            customer = Customer.Create(tenantId, request.DeviceFingerprint, restaurant.Currency);

        customer!.OpenAccount(request.Email, request.FullName, _passwordHasher.Hash(request.Password));

        if (isNew)
            await _customerRepository.AddAsync(customer, cancellationToken);
        else
            await _customerRepository.UpdateAsync(customer, cancellationToken);

        var tokens = await _sessionIssuer.IssueAsync(customer, request.IpAddress, familyId: null, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new CustomerAuthResult(tokens.AccessToken, tokens.RefreshToken, tokens.AccessTokenExpiry,
            CustomerProfileDto.From(customer));
    }
}
