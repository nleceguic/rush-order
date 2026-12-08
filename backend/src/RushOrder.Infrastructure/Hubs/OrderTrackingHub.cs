using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Security;

namespace RushOrder.Infrastructure.Hubs;

public sealed class OrderTrackingHub : Hub
{
    private readonly IOrderVerificationService _verificationService;

    public OrderTrackingHub(IOrderVerificationService verificationService)
        => _verificationService = verificationService;

    public static string TableGroup(Guid tableId) => $"table:{tableId}";

    public static string MenuGroup(Guid restaurantId) => $"menu:{restaurantId}";

    public static string OrderGroup(Guid orderId) => $"order:{orderId}";

    // Customer joins their order's tracking group after token verification
    public async Task JoinOrderTrackingAsync(string orderId, string? verificationToken)
    {
        if (string.IsNullOrWhiteSpace(verificationToken)) return;
        if (!Guid.TryParse(orderId, out var orderGuid)) return;
        if (!_verificationService.VerifyToken(orderGuid, verificationToken)) return;

        await Groups.AddToGroupAsync(Context.ConnectionId, OrderGroup(orderGuid));
    }

    /// <summary>
    /// Subscribes a guest to the table their session token was issued for, where service request
    /// updates arrive. The table comes from the validated token, never from the caller, so a guest
    /// cannot listen to another table. Connect with the token as access_token.
    /// </summary>
    public async Task JoinTableAsync()
    {
        var user = Context.User;
        if (user?.Identity?.IsAuthenticated != true
            || user.FindFirstValue(QrSessionClaims.TokenUse) != QrSessionClaims.TokenUseValue
            || !Guid.TryParse(user.FindFirstValue(QrSessionClaims.TableId), out var tableId))
            throw new HubException("Joining a table requires a valid table session token.");

        await Groups.AddToGroupAsync(Context.ConnectionId, TableGroup(tableId));
    }

    /// <summary>
    /// Subscribes a guest to availability changes on the menu of the restaurant their session
    /// token belongs to, so a dish that sells out stops being orderable without a reload.
    /// </summary>
    public async Task JoinMenuAsync()
    {
        var user = Context.User;
        if (user?.Identity?.IsAuthenticated != true
            || user.FindFirstValue(QrSessionClaims.TokenUse) != QrSessionClaims.TokenUseValue
            || !Guid.TryParse(user.FindFirstValue(QrSessionClaims.RestaurantId), out var restaurantId))
            throw new HubException("Following the menu requires a valid table session token.");

        await Groups.AddToGroupAsync(Context.ConnectionId, MenuGroup(restaurantId));
    }
}
