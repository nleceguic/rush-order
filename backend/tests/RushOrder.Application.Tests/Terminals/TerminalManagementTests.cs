using FluentAssertions;
using Moq;
using RushOrder.Application.Auth.Commands;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Terminals.Commands;
using RushOrder.Application.Terminals.Queries;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Terminals;

public sealed class TerminalManagementTests
{
    private readonly Mock<ICurrentTenantService> _tenant = new();
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IRestaurantRepository> _restaurants = new();
    private readonly Mock<ITerminalRepository> _terminals = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IDemoMode> _demo = new();
    private readonly Guid _managerId = Guid.NewGuid();

    public TerminalManagementTests()
    {
        _tenant.SetupGet(t => t.TenantId).Returns(TenantDefaults.TenantId);
        _currentUser.SetupGet(u => u.UserId).Returns(_managerId);
        _currentUser.SetupGet(u => u.Role).Returns(nameof(UserRole.Manager));
        _hasher.Setup(h => h.Hash(It.IsAny<string>())).Returns<string>(p => $"hash:{p}");
    }

    [Fact]
    public async Task Pair_ReturnsTheRawTokenOnce_AndStoresOnlyItsHash()
    {
        var restaurant = Restaurant.Create(TenantDefaults.TenantId, "Rincón", "Calle 1", "+34600000000", "r@example.com");
        _restaurants.Setup(r => r.GetByIdAsync(restaurant.Id, It.IsAny<CancellationToken>())).ReturnsAsync(restaurant);
        Terminal? stored = null;
        _terminals.Setup(t => t.AddAsync(It.IsAny<Terminal>(), It.IsAny<CancellationToken>()))
            .Callback<Terminal, CancellationToken>((t, _) => stored = t)
            .ReturnsAsync((Terminal t, CancellationToken _) => t);
        var handler = new PairTerminalCommandHandler(
            _tenant.Object, _currentUser.Object, _restaurants.Object, _terminals.Object, _unitOfWork.Object);

        var paired = await handler.Handle(new PairTerminalCommand(restaurant.Id, "Cocina"), CancellationToken.None);

        paired.Token.Length.Should().BeGreaterThanOrEqualTo(64);
        stored!.TokenHash.Should().Be(Terminal.HashToken(paired.Token));
        stored.PairedByUserId.Should().Be(_managerId);
        stored.RestaurantId.Should().Be(restaurant.Id);
        paired.Terminal.Name.Should().Be("Cocina");
    }

    [Fact]
    public async Task Pair_ForARestaurantOutsideTheTenant_IsNotFound()
    {
        var handler = new PairTerminalCommandHandler(
            _tenant.Object, _currentUser.Object, _restaurants.Object, _terminals.Object, _unitOfWork.Object);

        var act = () => handler.Handle(new PairTerminalCommand(Guid.NewGuid(), "Cocina"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Revoke_RevokesOnce()
    {
        var terminal = Terminal.Pair(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Sala", "hash", Guid.NewGuid());
        _terminals.Setup(t => t.GetByIdAsync(terminal.Id, It.IsAny<CancellationToken>())).ReturnsAsync(terminal);
        var handler = new RevokeTerminalCommandHandler(_currentUser.Object, _terminals.Object, _unitOfWork.Object, _demo.Object);

        var revoked = await handler.Handle(new RevokeTerminalCommand(terminal.Id), CancellationToken.None);

        revoked.RevokedAt.Should().NotBeNull();
        terminal.RevokedByUserId.Should().Be(_managerId);
        var again = () => handler.Handle(new RevokeTerminalCommand(terminal.Id), CancellationToken.None);
        await again.Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task Revoke_InThePublicDemo_IsRefusedAndLeavesTheTerminalWorking()
    {
        var terminal = Terminal.Pair(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Terminal demo", "hash", Guid.NewGuid());
        _terminals.Setup(t => t.GetByIdAsync(terminal.Id, It.IsAny<CancellationToken>())).ReturnsAsync(terminal);
        _demo.SetupGet(d => d.Enabled).Returns(true);
        _demo.SetupGet(d => d.TenantId).Returns(TenantDefaults.TenantId);
        var handler = new RevokeTerminalCommandHandler(_currentUser.Object, _terminals.Object, _unitOfWork.Object, _demo.Object);

        var act = () => handler.Handle(new RevokeTerminalCommand(terminal.Id), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
        terminal.IsRevoked.Should().BeFalse();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Staff_AreListedWithFirstNameInitialsAndRole()
    {
        var reference = new TerminalReference(TenantDefaults.TenantId, TenantDefaults.RestaurantId, Guid.NewGuid());
        var resolver = new Mock<ITerminalResolver>();
        resolver.Setup(r => r.ResolveAsync("token", It.IsAny<CancellationToken>())).ReturnsAsync(reference);
        _tenant.SetupGet(t => t.TenantId).Returns((Guid?)null);
        var marta = User.Create(TenantDefaults.TenantId, "marta@example.com", "pwd", "Marta", "ruiz", UserRole.Manager);
        _users.Setup(u => u.GetActiveWithPinByRestaurantAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([marta]);
        var handler = new GetTerminalStaffQueryHandler(resolver.Object, _tenant.Object, _users.Object);

        var staff = await handler.Handle(new GetTerminalStaffQuery("token"), CancellationToken.None);

        staff.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            UserId = marta.Id, DisplayName = "Marta", Initials = "MR", Role = "Manager"
        });
        _tenant.Verify(t => t.BindTenant(TenantDefaults.TenantId));
    }

    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Admin)]
    public async Task Manager_CannotResetAnOwnersPin(UserRole targetRole)
    {
        var target = User.Create(TenantDefaults.TenantId, "boss@example.com", "pwd", "Carlos", "García", targetRole);
        _users.Setup(u => u.GetByIdAsync(target.Id, It.IsAny<CancellationToken>())).ReturnsAsync(target);

        var act = () => PinHandler().Handle(new ResetStaffPinCommand(target.Id, "1111"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
        target.HasPin.Should().BeFalse();
    }

    [Fact]
    public async Task Owner_ResetsAnOwnersPin_AndAManagerAWaitersPin()
    {
        var owner = User.Create(TenantDefaults.TenantId, "owner@example.com", "pwd", "Carlos", "García", UserRole.Owner);
        var waiter = User.Create(TenantDefaults.TenantId, "waiter@example.com", "pwd", "Miguel", "López", UserRole.Waiter);
        _users.Setup(u => u.GetByIdAsync(owner.Id, It.IsAny<CancellationToken>())).ReturnsAsync(owner);
        _users.Setup(u => u.GetByIdAsync(waiter.Id, It.IsAny<CancellationToken>())).ReturnsAsync(waiter);

        await PinHandler().Handle(new ResetStaffPinCommand(waiter.Id, "2222"), CancellationToken.None);
        _currentUser.SetupGet(u => u.Role).Returns(nameof(UserRole.Owner));
        await PinHandler().Handle(new ResetStaffPinCommand(owner.Id, "333333"), CancellationToken.None);

        waiter.PinHash.Should().Be("hash:2222");
        owner.PinHash.Should().Be("hash:333333");
    }

    private SetPinCommandHandler PinHandler()
        => new(_currentUser.Object, _users.Object, _hasher.Object, _unitOfWork.Object);
}
