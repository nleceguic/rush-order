using FluentAssertions;
using Moq;
using RushOrder.Application.Auth.Commands;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Terminals;

public sealed class PinLoginCommandHandlerTests
{
    private const string RawToken = "terminal-token";

    private readonly Mock<ITerminalResolver> _resolver = new();
    private readonly Mock<ICurrentTenantService> _tenant = new();
    private readonly Mock<ITerminalRepository> _terminals = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IPinAttemptTracker> _attempts = new();
    private readonly Mock<IJwtTokenService> _jwt = new();
    private readonly Mock<IRefreshTokenRepository> _refreshTokens = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly FakeHasher _hasher = new();
    private readonly Terminal _terminal;
    private readonly User _waiter;
    private readonly PinLoginCommandHandler _handler;

    public PinLoginCommandHandlerTests()
    {
        _terminal = Terminal.Pair(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Sala 1", Terminal.HashToken(RawToken), Guid.NewGuid());
        _waiter = User.Create(TenantDefaults.TenantId, "waiter@example.com", "pwd", "Miguel", "López", UserRole.Waiter);
        _waiter.AddRestaurant(TenantDefaults.RestaurantId);
        _waiter.SetPinHash(_hasher.Hash("1234"));

        _resolver.Setup(r => r.ResolveAsync(RawToken, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TerminalReference(TenantDefaults.TenantId, TenantDefaults.RestaurantId, _terminal.Id));
        _terminals.Setup(t => t.GetByIdAsync(_terminal.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_terminal);
        _users.Setup(u => u.GetByIdAsync(_waiter.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_waiter);
        _jwt.Setup(j => j.GenerateRefreshToken()).Returns("refresh");
        _jwt.Setup(j => j.GenerateAccessToken(It.IsAny<User>(), It.IsAny<Guid>(), It.IsAny<Guid?>()))
            .Returns(new AccessTokenResult("access", "jti", DateTimeOffset.UtcNow.AddMinutes(15)));

        _handler = new PinLoginCommandHandler(
            _resolver.Object, _tenant.Object, _terminals.Object, _users.Object, _hasher,
            _attempts.Object, _jwt.Object, _refreshTokens.Object, _unitOfWork.Object);
    }


    [Fact]
    public async Task RightPin_IssuesStaffTokens_BindsTheTerminalTenant_AndClearsFailures()
    {
        var result = await _handler.Handle(new PinLoginCommand(RawToken, _waiter.Id, "1234"), CancellationToken.None);

        result.Tokens!.AccessToken.Should().Be("access");
        result.Tokens.RefreshToken.Should().Be("refresh");
        result.User!.Role.Should().Be(nameof(UserRole.Waiter));
        _tenant.Verify(t => t.BindTenant(TenantDefaults.TenantId));
        _attempts.Verify(a => a.ResetAsync(_terminal.Id, _waiter.Id, It.IsAny<CancellationToken>()));
        _refreshTokens.Verify(r => r.AddAsync(It.Is<RefreshToken>(t => t.UserId == _waiter.Id && t.TerminalId == _terminal.Id), It.IsAny<CancellationToken>()));
        _jwt.Verify(j => j.GenerateAccessToken(_waiter, _waiter.TenantId, _terminal.Id));
        _terminal.LastUsedAt.Should().NotBeNull();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task WrongPin_CountsAFailure_AndSaysOnlyInvalidPin()
    {
        var act = () => _handler.Handle(new PinLoginCommand(RawToken, _waiter.Id, "9999"), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage(PinLoginCommandHandler.InvalidPinMessage);
        _attempts.Verify(a => a.RecordFailureAsync(_terminal.Id, _waiter.Id, It.IsAny<CancellationToken>()));
        _jwt.Verify(j => j.GenerateAccessToken(It.IsAny<User>(), It.IsAny<Guid>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task TheFailureThatLocksOut_SaysSo()
    {
        _attempts.Setup(a => a.RecordFailureAsync(_terminal.Id, _waiter.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var act = () => _handler.Handle(new PinLoginCommand(RawToken, _waiter.Id, "9999"), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage(PinLoginCommandHandler.LockedOutMessage)
            .Where(e => e.Code == PinLoginCommandHandler.LockedOutCode);
    }

    [Fact]
    public async Task WhileLockedOut_EvenTheRightPinIsRefusedWithoutBeingChecked()
    {
        _attempts.Setup(a => a.IsLockedOutAsync(_terminal.Id, _waiter.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var act = () => _handler.Handle(new PinLoginCommand(RawToken, _waiter.Id, "1234"), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage(PinLoginCommandHandler.LockedOutMessage)
            .Where(e => e.Code == PinLoginCommandHandler.LockedOutCode);
        _hasher.Verifications.Should().Be(0);
    }

    [Fact]
    public async Task UnknownUser_FailsLikeAWrongPin_AfterTheSameHashCheck()
    {
        var unknownId = Guid.NewGuid();

        var act = () => _handler.Handle(new PinLoginCommand(RawToken, unknownId, "1234"), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage(PinLoginCommandHandler.InvalidPinMessage);
        _hasher.Verifications.Should().Be(1);
        _attempts.Verify(a => a.RecordFailureAsync(_terminal.Id, unknownId, It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task StaffOfAnotherRestaurant_CannotSignInOnThisTerminal()
    {
        var elsewhere = User.Create(TenantDefaults.TenantId, "other@example.com", "pwd", "Ana", "Ruiz", UserRole.Waiter);
        elsewhere.AddRestaurant(Guid.NewGuid());
        elsewhere.SetPinHash(_hasher.Hash("1234"));
        _users.Setup(u => u.GetByIdAsync(elsewhere.Id, It.IsAny<CancellationToken>())).ReturnsAsync(elsewhere);

        var act = () => _handler.Handle(new PinLoginCommand(RawToken, elsewhere.Id, "1234"), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage(PinLoginCommandHandler.InvalidPinMessage);
    }

    [Fact]
    public async Task UnknownOrRevokedTerminalToken_IsUnauthorized()
    {
        var act = () => _handler.Handle(new PinLoginCommand("revoked", _waiter.Id, "1234"), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
        _tenant.Verify(t => t.BindTenant(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task TerminalOfAnotherTenantThanTheCaller_IsUnauthorized()
    {
        _tenant.SetupGet(t => t.TenantId).Returns(Guid.NewGuid());

        var act = () => _handler.Handle(new PinLoginCommand(RawToken, _waiter.Id, "1234"), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    private sealed class FakeHasher : IPasswordHasher
    {
        public int Verifications { get; private set; }

        public string Hash(string password) => $"hash:{password}";

        public bool Verify(string password, string hash)
        {
            Verifications++;
            return hash == Hash(password);
        }
    }
}
