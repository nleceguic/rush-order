using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.TableServiceRequests.Commands;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.TableServiceRequests;

public sealed class StaffTableServiceRequestCommandHandlerTests
{
    private readonly Mock<ITableServiceRequestRepository> _requests = new();
    private readonly Mock<ITableRepository> _tables = new();
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private readonly Guid _staffUserId = Guid.NewGuid();
    private readonly Table _table = Table.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Mesa 3", 2);
    private readonly TableServiceRequest _request;

    public StaffTableServiceRequestCommandHandlerTests()
    {
        _request = TableServiceRequest.Create(
            TenantDefaults.TenantId, TenantDefaults.RestaurantId, _table.Id, TableServiceRequestType.CallWaiter);
        _currentUser.Setup(u => u.UserId).Returns(_staffUserId);
        _requests.Setup(r => r.GetByIdAsync(_request.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_request);
        _tables.Setup(t => t.GetByIdPublicAsync(_table.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_table);
    }

    private AcknowledgeTableServiceRequestCommandHandler AcknowledgeHandler() =>
        new(_requests.Object, _tables.Object, _currentUser.Object, _unitOfWork.Object);

    private ResolveTableServiceRequestCommandHandler ResolveHandler() =>
        new(_requests.Object, _tables.Object, _currentUser.Object, _unitOfWork.Object);

    [Fact]
    public async Task Acknowledge_Pending_RecordsTheStaffMemberAndSaves()
    {
        var dto = await AcknowledgeHandler().Handle(
            new AcknowledgeTableServiceRequestCommand(_request.Id), CancellationToken.None);

        dto.Status.Should().Be("Acknowledged");
        dto.TableName.Should().Be("Mesa 3");
        dto.AcknowledgedAt.Should().NotBeNull();
        _request.AcknowledgedByUserId.Should().Be(_staffUserId);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Acknowledge_AlreadyAcknowledged_IsABusinessRuleViolation()
    {
        _request.Acknowledge(Guid.NewGuid());

        var act = () => AcknowledgeHandler().Handle(
            new AcknowledgeTableServiceRequestCommand(_request.Id), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Acknowledge_UnknownOrOtherTenantRequest_IsNotFound()
    {
        var act = () => AcknowledgeHandler().Handle(
            new AcknowledgeTableServiceRequestCommand(Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Acknowledge_WithoutStaffUser_IsUnauthorized()
    {
        _currentUser.Setup(u => u.UserId).Returns((Guid?)null);

        var act = () => AcknowledgeHandler().Handle(
            new AcknowledgeTableServiceRequestCommand(_request.Id), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Resolve_Acknowledged_ClosesItAndRecordsTheStaffMember()
    {
        _request.Acknowledge(Guid.NewGuid());

        var dto = await ResolveHandler().Handle(
            new ResolveTableServiceRequestCommand(_request.Id), CancellationToken.None);

        dto.Status.Should().Be("Resolved");
        dto.ResolvedAt.Should().NotBeNull();
        _request.ResolvedByUserId.Should().Be(_staffUserId);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Resolve_AlreadyResolved_IsABusinessRuleViolation()
    {
        _request.Resolve(_staffUserId);

        var act = () => ResolveHandler().Handle(
            new ResolveTableServiceRequestCommand(_request.Id), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }
}
