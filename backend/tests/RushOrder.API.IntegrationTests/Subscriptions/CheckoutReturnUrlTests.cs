using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using RushOrder.API.Controllers;
using RushOrder.Application.Common.Options;
using RushOrder.Application.Subscriptions.Commands;
using RushOrder.Application.Subscriptions.DTOs;

namespace RushOrder.API.IntegrationTests.Subscriptions;

public sealed class CheckoutReturnUrlTests
{
    [Fact]
    public async Task Upgrade_SendsTheOwnerBackToTheWebAppNotToTheApi()
    {
        CreateCheckoutSessionCommand? sent = null;
        var mediator = new Mock<IMediator>();
        mediator
            .Setup(m => m.Send(It.IsAny<CreateCheckoutSessionCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CheckoutSessionDto>, CancellationToken>((command, _) => sent = (CreateCheckoutSessionCommand)command)
            .ReturnsAsync(new CheckoutSessionDto("https://checkout.example.com"));
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("api.example.org");
        var controller = new SubscriptionsController(
            mediator.Object,
            Microsoft.Extensions.Options.Options.Create(new FrontendOptions { BaseUrl = "https://app.example.org" }))
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };

        await controller.Upgrade(new CreateCheckoutSessionRequest(Guid.NewGuid()), CancellationToken.None);

        sent!.SuccessUrl.Should().Be("https://app.example.org/subscriptions/success");
        sent.CancelUrl.Should().Be("https://app.example.org/subscriptions");
    }
}
