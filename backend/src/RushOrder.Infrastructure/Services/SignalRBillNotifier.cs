using Microsoft.AspNetCore.SignalR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Infrastructure.Hubs;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.Infrastructure.Services;

/// <summary>
/// Sends BillUpdated to the guests at the table. It carries no figures: each phone reads the bill
/// again, which keeps what it shows in step with the server whatever the order of messages.
/// </summary>
public sealed class SignalRBillNotifier : IBillNotifier
{
    public const string Method = "BillUpdated";

    private readonly AfterCommitActions _afterCommit;
    private readonly IHubContext<OrderTrackingHub> _trackingHub;

    public SignalRBillNotifier(AfterCommitActions afterCommit, IHubContext<OrderTrackingHub> trackingHub)
    {
        _afterCommit = afterCommit;
        _trackingHub = trackingHub;
    }

    public void BillChanged(Guid tableId)
    {
        _afterCommit.Enqueue(() => _trackingHub.Clients
            .Group(OrderTrackingHub.TableGroup(tableId))
            .SendAsync(Method, tableId.ToString()));
    }
}
