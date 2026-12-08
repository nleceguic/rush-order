using FluentAssertions;
using RushOrder.Domain.Entities;

namespace RushOrder.Domain.Tests.Orders;

public sealed class OrderPushSubscriptionTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid OrderId = Guid.NewGuid();
    private const string Endpoint = "https://fcm.googleapis.com/fcm/send/abc";

    [Fact]
    public void Create_KeepsTheBrowserKeysAndLanguage()
    {
        var subscription = OrderPushSubscription.Create(TenantId, OrderId, Endpoint, "p256", "auth", "ca");

        subscription.TenantId.Should().Be(TenantId);
        subscription.OrderId.Should().Be(OrderId);
        subscription.Endpoint.Should().Be(Endpoint);
        subscription.P256dh.Should().Be("p256");
        subscription.Auth.Should().Be("auth");
        subscription.Language.Should().Be("ca");
    }

    [Fact]
    public void Create_UnknownLanguage_FallsBackToSpanish()
        => OrderPushSubscription.Create(TenantId, OrderId, Endpoint, "p256", "auth", "de")
            .Language.Should().Be("es");

    [Theory]
    [InlineData("http://push.example.com/x")]
    [InlineData("/relative")]
    [InlineData("")]
    public void Create_EndpointThatIsNotHttps_Throws(string endpoint)
    {
        var act = () => OrderPushSubscription.Create(TenantId, OrderId, endpoint, "p256", "auth", "es");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_WithoutKeys_Throws()
    {
        var act = () => OrderPushSubscription.Create(TenantId, OrderId, Endpoint, "", "auth", "es");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Renew_ReplacesKeysButKeepsTheEndpoint()
    {
        var subscription = OrderPushSubscription.Create(TenantId, OrderId, Endpoint, "old", "old", "es");

        subscription.Renew("new-p256", "new-auth", "en");

        subscription.Endpoint.Should().Be(Endpoint);
        subscription.P256dh.Should().Be("new-p256");
        subscription.Auth.Should().Be("new-auth");
        subscription.Language.Should().Be("en");
    }
}
