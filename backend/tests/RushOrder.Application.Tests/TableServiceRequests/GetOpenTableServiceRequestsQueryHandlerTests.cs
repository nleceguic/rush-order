using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.TableServiceRequests.Queries;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.TableServiceRequests;

public sealed class GetOpenTableServiceRequestsQueryHandlerTests
{
    private readonly Mock<ITableServiceRequestRepository> _requests = new();
    private readonly Mock<ITableRepository> _tables = new();

    [Fact]
    public async Task Handle_MapsOpenRequestsWithTheirTableNamesInRepositoryOrder()
    {
        var mesa2 = Table.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Mesa 2", 4);
        var mesa7 = Table.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Mesa 7", 4);
        var bill = TableServiceRequest.Create(
            TenantDefaults.TenantId, TenantDefaults.RestaurantId, mesa7.Id, TableServiceRequestType.RequestBill);
        var waiter = TableServiceRequest.Create(
            TenantDefaults.TenantId, TenantDefaults.RestaurantId, mesa2.Id, TableServiceRequestType.CallWaiter);
        waiter.Acknowledge(Guid.NewGuid());

        _requests.Setup(r => r.GetOpenByRestaurantAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([bill, waiter]);
        _tables.Setup(t => t.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([mesa2, mesa7]);

        var result = await new GetOpenTableServiceRequestsQueryHandler(_requests.Object, _tables.Object)
            .Handle(new GetOpenTableServiceRequestsQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        result.Select(r => (r.TableName, r.Type, r.Status)).Should().Equal(
            ("Mesa 7", "RequestBill", "Pending"),
            ("Mesa 2", "CallWaiter", "Acknowledged"));
    }

    [Fact]
    public async Task Handle_NothingOpen_ReturnsEmptyWithoutLoadingTables()
    {
        _requests.Setup(r => r.GetOpenByRestaurantAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await new GetOpenTableServiceRequestsQueryHandler(_requests.Object, _tables.Object)
            .Handle(new GetOpenTableServiceRequestsQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        result.Should().BeEmpty();
        _tables.VerifyNoOtherCalls();
    }
}
