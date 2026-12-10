using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Tables.Commands;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Tables.Commands;

public sealed class SaveFloorPlanLayoutCommandHandlerTests
{
    private readonly Mock<ITableRepository> _tables = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private SaveFloorPlanLayoutCommandHandler Handler() => new(_tables.Object, _unitOfWork.Object);

    private void Stored(params Table[] tables) =>
        _tables.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(tables);

    [Fact]
    public async Task Handle_SavesEveryTableInOneGo()
    {
        var a = Table.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Mesa 1", 2);
        var b = Table.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Mesa 2", 4);
        Stored(a, b);

        await Handler().Handle(new SaveFloorPlanLayoutCommand(TenantDefaults.RestaurantId,
        [
            new TableLayoutInput(a.Id, 10, 20, 100, 100, TableShape.Round),
            new TableLayoutInput(b.Id, 200, 20, 160, 96, TableShape.Square),
        ]), CancellationToken.None);

        a.Shape.Should().Be(TableShape.Round);
        a.PositionX.Should().Be(10);
        b.Width.Should().Be(160);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_TableOfAnotherRestaurant_SavesNothing()
    {
        var other = Table.Create(TenantDefaults.TenantId, Guid.NewGuid(), "Mesa 9", 2);
        Stored(other);

        var act = () => Handler().Handle(new SaveFloorPlanLayoutCommand(TenantDefaults.RestaurantId,
            [new TableLayoutInput(other.Id, 0, 0, 96, 96, TableShape.Square)]), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Validator_RejectsATableListedTwiceAndTinyTables()
    {
        var id = Guid.NewGuid();
        var result = new SaveFloorPlanLayoutCommandValidator().Validate(new SaveFloorPlanLayoutCommand(
            TenantDefaults.RestaurantId,
            [
                new TableLayoutInput(id, 0, 0, 96, 96, TableShape.Square),
                new TableLayoutInput(id, 0, 0, 10, 96, TableShape.Square),
            ]));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().HaveCount(2);
    }
}
