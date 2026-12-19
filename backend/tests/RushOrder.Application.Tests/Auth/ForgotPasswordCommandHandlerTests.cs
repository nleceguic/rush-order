using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using RushOrder.Application.Auth.Commands;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Options;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Tests.Auth;

public sealed class ForgotPasswordCommandHandlerTests
{
    [Theory]
    [InlineData("https://app.example.org")]
    [InlineData("https://app.example.org/")]
    public async Task Handle_KnownEmail_SendsALinkToTheWebApp(string baseUrl)
    {
        var user = User.Create(Guid.NewGuid(), "owner@example.org", "hash", "Ana", "Ruiz", UserRole.Owner);
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetActiveByEmailAsync("owner@example.org", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        var cache = new Mock<IAuthCacheService>();
        cache.Setup(c => c.StorePasswordResetAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync("token123");
        string? link = null;
        var notifications = new Mock<INotificationService>();
        notifications
            .Setup(n => n.SendPasswordResetAsync("owner@example.org", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, CancellationToken>((_, resetLink, _) => link = resetLink)
            .Returns(Task.CompletedTask);
        var handler = new ForgotPasswordCommandHandler(
            users.Object, cache.Object, notifications.Object,
            Microsoft.Extensions.Options.Options.Create(new FrontendOptions { BaseUrl = baseUrl }));

        await handler.Handle(new ForgotPasswordCommand("owner@example.org"), CancellationToken.None);

        link.Should().Be("https://app.example.org/reset-password?token=token123");
    }
}
