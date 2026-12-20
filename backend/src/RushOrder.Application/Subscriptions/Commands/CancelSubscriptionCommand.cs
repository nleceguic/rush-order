using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Subscriptions.Commands;

public sealed record CancelSubscriptionCommand(bool Immediately) : ICommand<Unit>;

public sealed class CancelSubscriptionCommandHandler : IRequestHandler<CancelSubscriptionCommand, Unit>
{
    private readonly ICurrentTenantService _currentTenant;
    private readonly ISubscriptionService _subscriptionService;
    private readonly IDemoMode _demo;

    public CancelSubscriptionCommandHandler(
        ICurrentTenantService currentTenant,
        ISubscriptionService subscriptionService,
        IDemoMode demo)
    {
        _currentTenant = currentTenant;
        _subscriptionService = subscriptionService;
        _demo = demo;
    }

    public async Task<Unit> Handle(CancelSubscriptionCommand request, CancellationToken cancellationToken)
    {
        // Every visitor is the demo restaurant's owner, and nobody bills it.
        if (_demo.Enabled)
            throw new ForbiddenAccessException("Subscriptions cannot be changed in the public demo.");

        var tenantId = _currentTenant.TenantId
            ?? throw new BusinessRuleException("Tenant context is required.");

        await _subscriptionService.CancelSubscriptionAsync(tenantId, request.Immediately, cancellationToken);
        return Unit.Value;
    }
}
