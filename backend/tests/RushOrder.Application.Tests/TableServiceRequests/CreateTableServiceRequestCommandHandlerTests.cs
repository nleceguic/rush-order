using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.TableServiceRequests.Commands;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.TableServiceRequests;

public sealed class CreateTableServiceRequestCommandHandlerTests
{
    private readonly Mock<ITableServiceRequestRepository> _requests = new();
    private readonly Mock<ITableRepository> _tables = new();
    private readonly Mock<ICurrentTenantService> _tenant = new();
    private readonly Mock<IQrSessionContext> _session = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly CreateTableServiceRequestCommandHandler _handler;

    private readonly Table _table = Table.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Mesa 7", 4);

    public CreateTableServiceRequestCommandHandlerTests()
    {
        _tenant.Setup(t => t.TenantId).Returns(TenantDefaults.TenantId);
        _tables.Setup(t => t.GetByIdPublicAsync(_table.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_table);
        _handler = new CreateTableServiceRequestCommandHandler(
            _requests.Object, _tables.Object, _tenant.Object, _session.Object, _unitOfWork.Object);
    }

    private void ActAsGuestAt(Guid tableId)
    {
        _session.Setup(s => s.IsGuest).Returns(true);
        _session.Setup(s => s.TableId).Returns(tableId);
    }

    [Fact]
    public async Task Handle_GuestAtTheTable_CreatesPendingRequestAndSaves()
    {
        ActAsGuestAt(_table.Id);

        var result = await _handler.Handle(
            new CreateTableServiceRequestCommand(_table.Id, TableServiceRequestType.CallWaiter), CancellationToken.None);

        result.Created.Should().BeTrue();
        result.Request.TableId.Should().Be(_table.Id);
        result.Request.TableName.Should().Be("Mesa 7");
        result.Request.RestaurantId.Should().Be(TenantDefaults.RestaurantId);
        result.Request.Type.Should().Be("CallWaiter");
        result.Request.Status.Should().Be("Pending");
        _requests.Verify(r => r.AddAsync(
            It.Is<TableServiceRequest>(sr => sr.TableId == _table.Id && sr.TenantId == TenantDefaults.TenantId),
            It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_OpenRequestOfSameType_ReturnsItWithoutCreatingAnother()
    {
        ActAsGuestAt(_table.Id);
        var existing = TableServiceRequest.Create(
            TenantDefaults.TenantId, TenantDefaults.RestaurantId, _table.Id, TableServiceRequestType.RequestBill);
        existing.Acknowledge(Guid.NewGuid());
        _requests.Setup(r => r.GetOpenByTableAsync(
                TenantDefaults.TenantId, _table.Id, TableServiceRequestType.RequestBill, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await _handler.Handle(
            new CreateTableServiceRequestCommand(_table.Id, TableServiceRequestType.RequestBill), CancellationToken.None);

        result.Created.Should().BeFalse();
        result.Request.Id.Should().Be(existing.Id);
        result.Request.Status.Should().Be("Acknowledged");
        _requests.Verify(r => r.AddAsync(It.IsAny<TableServiceRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_GuestOfAnotherTable_IsForbidden()
    {
        ActAsGuestAt(Guid.NewGuid());

        var act = () => _handler.Handle(
            new CreateTableServiceRequestCommand(_table.Id, TableServiceRequestType.CallWaiter), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
        _requests.Verify(r => r.AddAsync(It.IsAny<TableServiceRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_TableOfAnotherTenant_IsNotFound()
    {
        var foreignTable = Table.Create(Guid.NewGuid(), Guid.NewGuid(), "Mesa 1", 2);
        _tables.Setup(t => t.GetByIdPublicAsync(foreignTable.Id, It.IsAny<CancellationToken>())).ReturnsAsync(foreignTable);

        var act = () => _handler.Handle(
            new CreateTableServiceRequestCommand(foreignTable.Id, TableServiceRequestType.CallWaiter), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_StaffMayCreateForAnyTableOfTheirTenant()
    {
        var result = await _handler.Handle(
            new CreateTableServiceRequestCommand(_table.Id, TableServiceRequestType.CallWaiter), CancellationToken.None);

        result.Created.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_WithoutTenant_IsUnauthorized()
    {
        _tenant.Setup(t => t.TenantId).Returns((Guid?)null);

        var act = () => _handler.Handle(
            new CreateTableServiceRequestCommand(_table.Id, TableServiceRequestType.CallWaiter), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public void Validator_RejectsEmptyTableAndUnknownType()
    {
        var result = new CreateTableServiceRequestCommandValidator()
            .Validate(new CreateTableServiceRequestCommand(Guid.Empty, (TableServiceRequestType)42));

        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(["TableId", "Type"]);
    }
}
