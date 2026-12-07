using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Loyalty;

namespace RushOrder.Application.Customers.Accounts;

public record GetCustomerProfileQuery(Guid CustomerId) : IQuery<CustomerProfileDto>;

public sealed class GetCustomerProfileQueryHandler : IRequestHandler<GetCustomerProfileQuery, CustomerProfileDto>
{
    private readonly ICustomerRepository _customerRepository;

    public GetCustomerProfileQueryHandler(ICustomerRepository customerRepository)
        => _customerRepository = customerRepository;

    public async Task<CustomerProfileDto> Handle(GetCustomerProfileQuery request, CancellationToken cancellationToken)
    {
        var customer = await _customerRepository.GetByIdAsync(request.CustomerId, cancellationToken);
        if (customer is null || !customer.HasAccount)
            throw new NotFoundException(nameof(Customer), request.CustomerId);

        return CustomerProfileDto.From(customer);
    }
}

// Matches the customer app's LoyaltyDashboard. Points movements are not recorded
// yet, so the history is empty, and levels carry no benefits until they are defined.
public record LoyaltyDashboardDto(
    string Level,
    int Points,
    int? PointsToNext,
    int ProgressPercent,
    IReadOnlyList<string> CurrentBenefits,
    IReadOnlyList<string> NextBenefits,
    IReadOnlyList<object> History);

public record GetLoyaltyDashboardQuery(Guid CustomerId) : IQuery<LoyaltyDashboardDto>;

public sealed class GetLoyaltyDashboardQueryHandler : IRequestHandler<GetLoyaltyDashboardQuery, LoyaltyDashboardDto>
{
    private readonly ICustomerRepository _customerRepository;

    public GetLoyaltyDashboardQueryHandler(ICustomerRepository customerRepository)
        => _customerRepository = customerRepository;

    public async Task<LoyaltyDashboardDto> Handle(GetLoyaltyDashboardQuery request, CancellationToken cancellationToken)
    {
        var customer = await _customerRepository.GetByIdAsync(request.CustomerId, cancellationToken);
        if (customer is null || !customer.HasAccount)
            throw new NotFoundException(nameof(Customer), request.CustomerId);

        var points = customer.LoyaltyPoints;
        var levelStart = LoyaltyPolicy.Levels.Last(l => points >= l.MinPoints).MinPoints;
        var next = LoyaltyPolicy.NextLevelThreshold(points);
        var progress = next is { } target
            ? (int)Math.Floor(100m * (points - levelStart) / (target - levelStart))
            : 100;

        return new LoyaltyDashboardDto(
            customer.LoyaltyLevel.ToString(),
            points,
            next is { } n ? n - points : null,
            progress,
            [],
            [],
            []);
    }
}
