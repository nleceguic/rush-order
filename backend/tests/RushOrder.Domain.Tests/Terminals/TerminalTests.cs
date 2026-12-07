using FluentAssertions;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Domain.Tests.Terminals;

public sealed class TerminalTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();

    private static Terminal NewTerminal(string name = "Sala 1")
        => Terminal.Pair(TenantDefaults.TenantId, TenantDefaults.RestaurantId, name, Terminal.HashToken("raw"), OwnerId);

    [Fact]
    public void Pair_StoresTheHashAndWhoPairedIt()
    {
        var terminal = NewTerminal("  Cocina  ");

        terminal.Name.Should().Be("Cocina");
        terminal.TokenHash.Should().Be(Terminal.HashToken("raw"));
        terminal.PairedByUserId.Should().Be(OwnerId);
        terminal.IsRevoked.Should().BeFalse();
        terminal.LastUsedAt.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Pair_RejectsABlankName(string name)
        => FluentActions.Invoking(() => NewTerminal(name)).Should().Throw<ArgumentException>();

    [Fact]
    public void Pair_RejectsAnOverlongName()
        => FluentActions.Invoking(() => NewTerminal(new string('x', Terminal.MaxNameLength + 1)))
            .Should().Throw<ArgumentException>();

    [Fact]
    public void HashToken_IsStableAndNeverTheTokenItself()
    {
        Terminal.HashToken("abc").Should().Be(Terminal.HashToken("abc"))
            .And.NotBe("abc")
            .And.HaveLength(64);
        Terminal.HashToken("abc").Should().NotBe(Terminal.HashToken("abd"));
    }

    [Fact]
    public void Revoke_RecordsWhoAndWhen_AndCannotHappenTwice()
    {
        var terminal = NewTerminal();
        var managerId = Guid.NewGuid();

        terminal.Revoke(managerId);

        terminal.IsRevoked.Should().BeTrue();
        terminal.RevokedByUserId.Should().Be(managerId);
        terminal.RevokedAt.Should().NotBeNull();
        FluentActions.Invoking(() => terminal.Revoke(managerId)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void RecordUse_StampsLastUse()
    {
        var terminal = NewTerminal();

        terminal.RecordUse();

        terminal.LastUsedAt.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void User_HasNoPinUntilOneIsSet()
    {
        var user = User.Create(TenantDefaults.TenantId, "ana@example.com", "hash", "Ana", "López", UserRole.Waiter);
        user.HasPin.Should().BeFalse();

        user.SetPinHash("pin-hash");

        user.HasPin.Should().BeTrue();
        user.PinHash.Should().Be("pin-hash");
        FluentActions.Invoking(() => user.SetPinHash(" ")).Should().Throw<ArgumentException>();
    }
}
