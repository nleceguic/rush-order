using FluentAssertions;
using RushOrder.Application.Tests.Analytics;
using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Tables.Queries;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Tables.Queries;

public sealed class GetTableFloorPlanQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 19, 0, 0, TimeSpan.Zero);

    private readonly Mock<ITableRepository> _tables = new();
    private readonly Mock<IOrderRepository> _orders = new();
    private readonly Mock<ITableServiceRequestRepository> _requests = new();
    private readonly Mock<IReservationRepository> _reservations = new();

    [Fact]
    public async Task Handle_ReportsLayoutSeatingBillRequestsAndHeldBookings()
    {
        var seated = Table.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Mesa 7", 4, "Salón");
        seated.SetLayout(500, 280, 150, 110, TableShape.Round);
        seated.Open(4, null);
        var held = Table.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Mesa 3", 4, "Salón");
        held.MarkReserved();
        _tables.Setup(r => r.GetByRestaurantAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([seated, held]);
        _orders.Setup(r => r.GetActiveByRestaurantAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _requests.Setup(r => r.GetOpenByRestaurantAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                TableServiceRequest.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, seated.Id, TableServiceRequestType.RequestBill),
                TableServiceRequest.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, held.Id, TableServiceRequestType.CallWaiter),
            ]);
        var booking = Reservation.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId,
            "Lucía", null, "+34600000000", 4, Now.AddMinutes(45), "ABC123");
        booking.AssignTable(held.Id);
        _reservations.Setup(r => r.GetAwaitingWithTableAsync(
                TenantDefaults.RestaurantId, It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([booking]);

        var handler = new GetTableFloorPlanQueryHandler(
            _tables.Object, _orders.Object, _requests.Object, _reservations.Object, new FixedTimeProvider(Now));
        var plan = await handler.Handle(new GetTableFloorPlanQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        var mesa7 = plan.Single(t => t.Name == "Mesa 7");
        mesa7.Shape.Should().Be("Round");
        mesa7.Width.Should().Be(150);
        mesa7.GuestCount.Should().Be(4);
        mesa7.OccupiedSince.Should().NotBeNull();
        mesa7.BillRequested.Should().BeTrue();
        mesa7.NextReservationAt.Should().BeNull();

        var mesa3 = plan.Single(t => t.Name == "Mesa 3");
        mesa3.BillRequested.Should().BeFalse();
        mesa3.NextReservationAt.Should().Be(Now.AddMinutes(45));
    }
}
