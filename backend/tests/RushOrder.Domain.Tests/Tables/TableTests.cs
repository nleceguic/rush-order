using FluentAssertions;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Domain.Tests.Tables;

public sealed class TableTests
{
    private static readonly Guid WaiterId = Guid.NewGuid();

    private static Table NewTable(string name = "Mesa 1")
        => Table.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, name, 4, "Salón");

    // ── Layout ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Create_IsASquareOfDefaultSize()
    {
        var table = NewTable();

        table.Shape.Should().Be(TableShape.Square);
        table.Width.Should().Be(Table.DefaultSize);
        table.Height.Should().Be(Table.DefaultSize);
    }

    [Fact]
    public void SetLayout_StoresPositionSizeAndShape()
    {
        var table = NewTable();

        table.SetLayout(120, 80, 140, 100, TableShape.Round);

        table.PositionX.Should().Be(120);
        table.PositionY.Should().Be(80);
        table.Width.Should().Be(140);
        table.Height.Should().Be(100);
        table.Shape.Should().Be(TableShape.Round);
    }

    [Theory]
    [InlineData(-1, 0, 96, 96)]
    [InlineData(0, 0, 20, 96)]
    [InlineData(0, 0, 96, 1000)]
    public void SetLayout_RejectsOutOfRangeValues(double x, double y, double width, double height)
    {
        var act = () => NewTable().SetLayout(x, y, width, height, TableShape.Square);

        act.Should().Throw<ArgumentException>();
    }

    // ── Open ───────────────────────────────────────────────────────────────────

    [Fact]
    public void Open_SeatsGuestsAndStartsTheClock()
    {
        var table = NewTable();

        table.Open(3, WaiterId);

        table.Status.Should().Be(TableStatus.Occupied);
        table.GuestCount.Should().Be(3);
        table.WaiterId.Should().Be(WaiterId);
        table.OccupiedSince.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5));
        table.DomainEvents.OfType<TableStatusChangedEvent>().Should().ContainSingle()
            .Which.NewStatus.Should().Be(TableStatus.Occupied);
    }

    [Fact]
    public void Open_WorksOnAReservedTable()
    {
        var table = NewTable();
        table.MarkReserved();

        table.Open(2, null);

        table.Status.Should().Be(TableStatus.Occupied);
    }

    [Theory]
    [InlineData(TableStatus.Occupied)]
    [InlineData(TableStatus.Cleaning)]
    public void Open_RefusesATableThatIsNotFreeOrReserved(TableStatus status)
    {
        var table = NewTable();
        table.SetStatus(status);

        var act = () => table.Open(2, null);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Open_RejectsZeroGuests()
    {
        var act = () => NewTable().Open(0, null);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void LeavingOccupied_ForgetsTheGuests()
    {
        var table = NewTable();
        table.Open(3, WaiterId);

        table.MarkCleaning();

        table.GuestCount.Should().BeNull();
        table.OccupiedSince.Should().BeNull();
        table.WaiterId.Should().BeNull();
    }

    // ── Clean ──────────────────────────────────────────────────────────────────

    [Fact]
    public void MarkClean_FreesATableWaitingToBeCleaned()
    {
        var table = NewTable();
        table.MarkCleaning();

        table.MarkClean();

        table.Status.Should().Be(TableStatus.Free);
    }

    [Fact]
    public void MarkClean_RefusesAnOccupiedTable()
    {
        var table = NewTable();
        table.Open(2, null);

        var act = () => table.MarkClean();

        act.Should().Throw<InvalidOperationException>();
    }

    // ── Move ───────────────────────────────────────────────────────────────────

    [Fact]
    public void TakeOverFrom_MovesTheGuestsAndLeavesTheOldTableForCleaning()
    {
        var source = NewTable("Mesa 1");
        source.Open(4, WaiterId);
        var since = source.OccupiedSince;
        var target = NewTable("Mesa 2");

        target.TakeOverFrom(source);

        target.Status.Should().Be(TableStatus.Occupied);
        target.GuestCount.Should().Be(4);
        target.OccupiedSince.Should().Be(since);
        target.WaiterId.Should().Be(WaiterId);
        source.Status.Should().Be(TableStatus.Cleaning);
        source.GuestCount.Should().BeNull();
    }

    [Fact]
    public void TakeOverFrom_RefusesATargetThatIsNotFree()
    {
        var source = NewTable("Mesa 1");
        source.Open(2, null);
        var target = NewTable("Mesa 2");
        target.MarkReserved();

        var act = () => target.TakeOverFrom(source);

        act.Should().Throw<InvalidOperationException>();
        source.Status.Should().Be(TableStatus.Occupied);
    }

    [Fact]
    public void TakeOverFrom_RefusesASourceThatIsNotOccupied()
    {
        var act = () => NewTable("Mesa 2").TakeOverFrom(NewTable("Mesa 1"));

        act.Should().Throw<InvalidOperationException>();
    }
}
