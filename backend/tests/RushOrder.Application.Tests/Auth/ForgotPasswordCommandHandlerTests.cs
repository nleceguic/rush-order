using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RushOrder.Application.Auth.Commands;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Tests.Auth;

public sealed class ForgotPasswordCommandHandlerTests
{
    private const string Email = "owner@example.org";

    private readonly User _user = User.Create(Guid.NewGuid(), Email, "hash", "Ana", "Ruiz", UserRole.Owner);
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IAuthCacheService> _cache = new();
    private readonly Mock<INotificationService> _notifications = new();

    public ForgotPasswordCommandHandlerTests()
    {
        _users.Setup(r => r.GetActiveByEmailAsync(Email, It.IsAny<CancellationToken>())).ReturnsAsync(_user);
        _cache.Setup(c => c.StorePasswordResetAsync(_user.Id, It.IsAny<CancellationToken>())).ReturnsAsync("token123");
    }

    [Fact]
    public async Task Handle_KnownEmail_SendsTheToken()
    {
        await HandleAsync(Mock.Of<IDemoMode>());

        _notifications.Verify(n => n.SendPasswordResetAsync(Email, "token123", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_MailServerDown_AnswersAsForAnUnknownEmail()
    {
        _notifications
            .Setup(n => n.SendPasswordResetAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("connection refused"));

        await FluentActions.Awaiting(() => HandleAsync(Mock.Of<IDemoMode>())).Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_DemoStaff_SendsNothing()
    {
        await HandleAsync(Mock.Of<IDemoMode>(d => d.Enabled && d.TenantId == _user.TenantId));

        _cache.VerifyNoOtherCalls();
        _notifications.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_AnotherRestaurantInTheDemo_StillGetsItsEmail()
    {
        await HandleAsync(Mock.Of<IDemoMode>(d => d.Enabled && d.TenantId == Guid.NewGuid()));

        _notifications.Verify(n => n.SendPasswordResetAsync(Email, "token123", It.IsAny<CancellationToken>()), Times.Once);
    }

    private Task HandleAsync(IDemoMode demo) =>
        new ForgotPasswordCommandHandler(
                _users.Object, _cache.Object, _notifications.Object, demo,
                NullLogger<ForgotPasswordCommandHandler>.Instance)
            .Handle(new ForgotPasswordCommand(Email), CancellationToken.None);
}
