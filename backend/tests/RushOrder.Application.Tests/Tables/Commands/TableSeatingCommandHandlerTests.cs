using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Tables.Commands;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.ValueObjects;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Tables.Commands;

public sealed class TableSeatingCommandHandlerTests
{
    private static readonly Guid WaiterId = Guid.NewGuid();

    private readonly Mock<ITableRepository> _tables = new();
    private readonly Mock<IOrderRepository> _orders = new();
    private readonly Mock<IReservationRepository> _reservations = new();
    private readonly Mock<ITableServiceRequestRepository> _requests = new();
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    public TableSeatingCommandHandlerTests() => _currentUser.Setup(u => u.UserId).Returns(WaiterId);

    private Table Stored(string name, TableStatus status = TableStatus.Free, Guid? restaurantId = null)
    {
        var table = Table.Create(TenantDefaults.TenantId, restaurantId ?? TenantDefaults.RestaurantId, name, 4, "Salón");
        if (status != TableStatus.Free) table.SetStatus(status);
        _tables.Setup(r => r.GetByIdAsync(table.Id, It.IsAny<CancellationToken>())).ReturnsAsync(table);
        return table;
    }

    private OpenTableCommandHandler OpenHandler() =>
        new(_tables.Object, _reservations.Object, _currentUser.Object, _unitOfWork.Object);

    private MoveTableCommandHandler MoveHandler() =>
        new(_tables.Object, _orders.Object, _requests.Object, _unitOfWork.Object);

    // ── Open ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Open_FreeTable_SeatsGuestsWithTheSignedInWaiter()
    {
        var table = Stored("Mesa 1");

        await OpenHandler().Handle(new OpenTableCommand(table.Id, 3), CancellationToken.None);

        table.Status.Should().Be(TableStatus.Occupied);
        table.GuestCount.Should().Be(3);
        table.WaiterId.Should().Be(WaiterId);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Open_ReservedTable_SeatsTheBookingHoldingIt()
    {
        var table = Stored("Mesa 3", TableStatus.Reserved);
        var reservation = Reservation.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId,
            "Lucía", null, "+34600000000", 4, DateTimeOffset.UtcNow.AddMinutes(10), "ABC123");
        reservation.AssignTable(table.Id);
        _reservations.Setup(r => r.GetNextAssignedToTableAsync(table.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        await OpenHandler().Handle(new OpenTableCommand(table.Id, 4), CancellationToken.None);

        reservation.Status.Should().Be(ReservationStatus.Seated);
        table.Status.Should().Be(TableStatus.Occupied);
    }

    [Fact]
    public async Task Open_OccupiedTable_IsRefused()
    {
        var table = Stored("Mesa 1", TableStatus.Occupied);

        var act = () => OpenHandler().Handle(new OpenTableCommand(table.Id, 2), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.Code.Should().Be("table_not_free");
    }

    // ── Clean ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Clean_TableWaitingForCleaning_BecomesFree()
    {
        var table = Stored("Mesa 6", TableStatus.Cleaning);

        await new MarkTableCleanCommandHandler(_tables.Object, _unitOfWork.Object)
            .Handle(new MarkTableCleanCommand(table.Id), CancellationToken.None);

        table.Status.Should().Be(TableStatus.Free);
    }

    [Fact]
    public async Task Clean_FreeTable_IsRefused()
    {
        var table = Stored("Mesa 6");

        var act = () => new MarkTableCleanCommandHandler(_tables.Object, _unitOfWork.Object)
            .Handle(new MarkTableCleanCommand(table.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.Code.Should().Be("table_not_cleaning");
    }

    // ── Move ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Move_TakesUnpaidOrdersAndOpenRequestsToTheFreeTable()
    {
        var source = Stored("Mesa 7");
        source.Open(4, WaiterId);
        var target = Stored("Mesa 10");
        var order = new OrderBuilder().Build();
        order.AddItem(Guid.NewGuid(), "Caña", new Money(2.5m, "EUR"), 1);
        _orders.Setup(r => r.GetUnpaidByTableAsync(source.TenantId, source.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([order]);
        var billRequest = TableServiceRequest.Create(
            source.TenantId, source.RestaurantId, source.Id, TableServiceRequestType.RequestBill);
        _requests.Setup(r => r.GetOpenByTableAsync(
                source.TenantId, source.Id, TableServiceRequestType.RequestBill, It.IsAny<CancellationToken>()))
            .ReturnsAsync(billRequest);

        await MoveHandler().Handle(new MoveTableCommand(source.Id, target.Id), CancellationToken.None);

        order.TableId.Should().Be(target.Id);
        billRequest.TableId.Should().Be(target.Id);
        target.Status.Should().Be(TableStatus.Occupied);
        target.GuestCount.Should().Be(4);
        source.Status.Should().Be(TableStatus.Cleaning);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Move_ToATableThatIsNotFree_IsRefused()
    {
        var source = Stored("Mesa 7");
        source.Open(2, null);
        var target = Stored("Mesa 2", TableStatus.Occupied);

        var act = () => MoveHandler().Handle(new MoveTableCommand(source.Id, target.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.Code.Should().Be("table_not_free");
        source.Status.Should().Be(TableStatus.Occupied);
    }

    [Fact]
    public async Task Move_FromATableNobodySitsAt_IsRefused()
    {
        var source = Stored("Mesa 1");
        var target = Stored("Mesa 2");

        var act = () => MoveHandler().Handle(new MoveTableCommand(source.Id, target.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.Code.Should().Be("table_not_occupied");
    }

    [Fact]
    public async Task Move_ToAnotherRestaurant_IsRefused()
    {
        var source = Stored("Mesa 7");
        source.Open(2, null);
        var target = Stored("Mesa 1", restaurantId: Guid.NewGuid());

        var act = () => MoveHandler().Handle(new MoveTableCommand(source.Id, target.Id), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }
}
