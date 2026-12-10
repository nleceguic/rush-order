using FluentAssertions;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Domain.Tests.TableServiceRequests;

public sealed class TableServiceRequestTests
{
    private static readonly Guid StaffUserId = Guid.NewGuid();

    private static TableServiceRequest NewRequest(TableServiceRequestType type = TableServiceRequestType.CallWaiter)
        => TableServiceRequest.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, TenantDefaults.TableId, type);

    // ── Create ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Create_StartsPendingAndOpen()
    {
        var request = NewRequest(TableServiceRequestType.RequestBill);

        request.Status.Should().Be(TableServiceRequestStatus.Pending);
        request.Type.Should().Be(TableServiceRequestType.RequestBill);
        request.IsOpen.Should().BeTrue();
        request.TenantId.Should().Be(TenantDefaults.TenantId);
        request.RestaurantId.Should().Be(TenantDefaults.RestaurantId);
        request.TableId.Should().Be(TenantDefaults.TableId);
        request.AcknowledgedAt.Should().BeNull();
        request.ResolvedAt.Should().BeNull();
    }

    [Fact]
    public void Create_RaisesCreatedEvent()
    {
        var request = NewRequest();

        request.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<TableServiceRequestCreatedEvent>()
            .Which.Should().Match<TableServiceRequestCreatedEvent>(e =>
                e.RequestId == request.Id
                && e.TableId == TenantDefaults.TableId
                && e.RestaurantId == TenantDefaults.RestaurantId
                && e.Type == TableServiceRequestType.CallWaiter);
    }

    [Fact]
    public void Create_WithEmptyTable_Throws()
    {
        var act = () => TableServiceRequest.Create(
            TenantDefaults.TenantId, TenantDefaults.RestaurantId, Guid.Empty, TableServiceRequestType.CallWaiter);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_WithUnknownType_Throws()
    {
        var act = () => NewRequest((TableServiceRequestType)99);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    // ── Acknowledge ────────────────────────────────────────────────────────────

    [Fact]
    public void Acknowledge_Pending_RecordsWhoAndWhenAndRaisesEvent()
    {
        var request = NewRequest();
        request.ClearDomainEvents();

        request.Acknowledge(StaffUserId);

        request.Status.Should().Be(TableServiceRequestStatus.Acknowledged);
        request.AcknowledgedByUserId.Should().Be(StaffUserId);
        request.AcknowledgedAt.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5));
        request.IsOpen.Should().BeTrue();
        request.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<TableServiceRequestStatusChangedEvent>()
            .Which.NewStatus.Should().Be(TableServiceRequestStatus.Acknowledged);
    }

    [Fact]
    public void Acknowledge_Twice_Throws()
    {
        var request = NewRequest();
        request.Acknowledge(StaffUserId);

        var act = () => request.Acknowledge(Guid.NewGuid());

        act.Should().Throw<InvalidOperationException>();
        request.AcknowledgedByUserId.Should().Be(StaffUserId);
    }

    [Fact]
    public void Acknowledge_Resolved_Throws()
    {
        var request = NewRequest();
        request.Resolve(StaffUserId);

        var act = () => request.Acknowledge(StaffUserId);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Acknowledge_WithoutStaffUser_Throws()
    {
        var act = () => NewRequest().Acknowledge(Guid.Empty);

        act.Should().Throw<ArgumentException>();
    }

    // ── Resolve ────────────────────────────────────────────────────────────────

    [Fact]
    public void Resolve_Acknowledged_ClosesItAndRaisesEvent()
    {
        var request = NewRequest();
        request.Acknowledge(StaffUserId);
        request.ClearDomainEvents();

        request.Resolve(StaffUserId);

        request.Status.Should().Be(TableServiceRequestStatus.Resolved);
        request.IsOpen.Should().BeFalse();
        request.ResolvedByUserId.Should().Be(StaffUserId);
        request.ResolvedAt.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5));
        request.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<TableServiceRequestStatusChangedEvent>()
            .Which.NewStatus.Should().Be(TableServiceRequestStatus.Resolved);
    }

    [Fact]
    public void Resolve_PendingDirectly_IsAllowedAndLeavesAcknowledgementEmpty()
    {
        var request = NewRequest();

        request.Resolve(StaffUserId);

        request.Status.Should().Be(TableServiceRequestStatus.Resolved);
        request.AcknowledgedAt.Should().BeNull();
        request.AcknowledgedByUserId.Should().BeNull();
    }

    [Fact]
    public void Resolve_BySystem_LeavesResolverEmpty()
    {
        var request = NewRequest(TableServiceRequestType.RequestBill);

        request.Resolve(staffUserId: null);

        request.Status.Should().Be(TableServiceRequestStatus.Resolved);
        request.ResolvedByUserId.Should().BeNull();
    }

    [Fact]
    public void Resolve_Twice_Throws()
    {
        var request = NewRequest();
        request.Resolve(StaffUserId);

        var act = () => request.Resolve(StaffUserId);

        act.Should().Throw<InvalidOperationException>();
    }

    // ── MoveToTable ────────────────────────────────────────────────────────────

    [Fact]
    public void MoveToTable_OpenRequest_FollowsTheGuests()
    {
        var request = NewRequest(TableServiceRequestType.RequestBill);
        var newTable = Guid.NewGuid();

        request.MoveToTable(newTable);

        request.TableId.Should().Be(newTable);
    }

    [Fact]
    public void MoveToTable_ResolvedRequest_Throws()
    {
        var request = NewRequest();
        request.Resolve(StaffUserId);

        var act = () => request.MoveToTable(Guid.NewGuid());

        act.Should().Throw<InvalidOperationException>();
    }
}
