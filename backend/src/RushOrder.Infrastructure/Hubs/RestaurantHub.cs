using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Infrastructure.Hubs;

[Authorize]
public sealed class RestaurantHub : Hub
{
    private readonly ICurrentTenantService _currentTenant;
    private readonly IRestaurantRepository _restaurants;

    public RestaurantHub(ICurrentTenantService currentTenant, IRestaurantRepository restaurants)
    {
        _currentTenant = currentTenant;
        _restaurants = restaurants;
    }

    // Client joins the general restaurant group (all staff)
    public async Task JoinRestaurantAsync(string restaurantId)
    {
        await EnsureOwnRestaurantAsync(restaurantId);
        await Groups.AddToGroupAsync(Context.ConnectionId, $"restaurant:{restaurantId}");
    }

    // Client joins the kitchen-only group (KDS screen)
    public async Task JoinKitchenAsync(string restaurantId)
    {
        await EnsureOwnRestaurantAsync(restaurantId);
        await Groups.AddToGroupAsync(Context.ConnectionId, $"kitchen:{restaurantId}");
    }

    // Staff acknowledges receipt of a new order — can be used for logging/auditing
    public Task AcknowledgeOrderAsync(string orderId)
    {
        // Acknowledgment received — implementation can log or update state if needed
        return Task.CompletedTask;
    }

    public override async Task OnConnectedAsync()
    {
        var tid = Context.User?.FindFirst("tid")?.Value;
        if (!string.IsNullOrEmpty(tid))
            await Groups.AddToGroupAsync(Context.ConnectionId, $"tenant:{tid}");

        await base.OnConnectedAsync();
    }

    // Groups are keyed by restaurant id only, so without this check a user of tenant A
    // could join tenant B's group and receive its orders. The lookup runs under the
    // caller's tenant (EF filter + RLS), so another tenant's restaurant is "not found".
    private async Task EnsureOwnRestaurantAsync(string restaurantId)
    {
        if (!Guid.TryParse(Context.User?.FindFirst("tid")?.Value, out var tenantId)
            || !_currentTenant.TryUseTenant(tenantId)
            || !Guid.TryParse(restaurantId, out var id)
            || await _restaurants.GetByIdAsync(id) is null)
            throw new HubException("Restaurant not found.");
    }
}
