using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Subscriptions.Commands;

namespace RushOrder.Application.Tests.Subscriptions;

public sealed class DemoSubscriptionTests
{
    private readonly Mock<ISubscriptionService> _subscriptions = new();
    private readonly ICurrentTenantService _tenant = Mock.Of<ICurrentTenantService>(t => t.TenantId == Guid.NewGuid());
    private readonly IDemoMode _demo = Mock.Of<IDemoMode>(d => d.Enabled);

    [Fact]
    public async Task Cancel_InTheDemo_IsRefused()
    {
        var handler = new CancelSubscriptionCommandHandler(_tenant, _subscriptions.Object, _demo);

        await FluentActions.Awaiting(() => handler.Handle(new CancelSubscriptionCommand(true), CancellationToken.None))
            .Should().ThrowAsync<ForbiddenAccessException>();
        _subscriptions.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Checkout_InTheDemo_IsRefused()
    {
        var handler = new CreateCheckoutSessionCommandHandler(
            _tenant, _subscriptions.Object, Mock.Of<IPlanRepository>(), _demo);

        await FluentActions.Awaiting(() => handler.Handle(
                new CreateCheckoutSessionCommand(Guid.NewGuid(), "monthly", "https://app.example.org", "https://app.example.org"),
                CancellationToken.None))
            .Should().ThrowAsync<ForbiddenAccessException>();
        _subscriptions.VerifyNoOtherCalls();
    }
}
