using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RushOrder.API.Common;
using RushOrder.API.RateLimiting;
using RushOrder.Application.Common.Security;
using RushOrder.Application.Orders.Commands;
using RushOrder.Application.Orders.DTOs;
using RushOrder.Application.Orders.Push;
using RushOrder.Application.Orders.Queries;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Identity;

namespace RushOrder.API.Controllers;

[Route("api/v1/orders")]
public sealed class OrdersController : ApiController
{
    // POST /api/v1/orders
    // Guests order with the table session token issued by GET /api/v1/qr/{qrCode}; staff with their own token.
    [HttpPost]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EnableRateLimiting(RateLimitPolicies.TableSessionOrders)]
    [ProducesResponseType(typeof(ApiResponse<CreateOrderResult>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest req, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var items = req.Items
                .Select(i => new CreateOrderItemInput(i.ProductId, i.Quantity, i.Notes, i.OptionIds))
                .ToList()
                .AsReadOnly();

            var result = await Mediator.Send(
                new CreateOrderCommand(
                    req.TableId, req.CustomerId, items, req.Notes, req.Source,
                    req.RedeemedPoints ?? 0, await SignedInCustomerIdAsync(), req.RequestId), ct);

            return CreatedData(result, $"/api/v1/orders/{result.OrderId}");
        });

    // The endpoint is anonymous, so the customer scheme is not run by the pipeline:
    // authenticate it here. An invalid or missing customer token means a guest.
    private async Task<Guid?> SignedInCustomerIdAsync()
    {
        var result = await HttpContext.AuthenticateAsync(CustomerAuthentication.Scheme);
        if (!result.Succeeded || !result.Principal.IsInRole(CustomerAuthentication.Role))
            return null;

        return Guid.TryParse(result.Principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id) ? id : null;
    }

    // GET /api/v1/orders?restaurantId=...&status=...&page=1&pageSize=20
    [HttpGet]
    // Kitchen: the KDS lists active orders through this endpoint.
    [Authorize(Roles = "Admin,Owner,Manager,Waiter,Kitchen")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<OrderSummaryDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> GetOrders(
        [FromQuery] Guid restaurantId,
        [FromQuery] OrderStatus? status,
        [FromQuery] DateTimeOffset? dateFrom,
        [FromQuery] DateTimeOffset? dateTo,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(
                new GetOrdersByRestaurantQuery(restaurantId, status, dateFrom?.ToUniversalTime(), dateTo?.ToUniversalTime(), page, pageSize), ct);
            return OkPaged(result);
        });

    // GET /api/v1/orders/board?restaurantId=...
    [HttpGet("board")]
    [Authorize(Roles = "Admin,Owner,Manager,Waiter,Kitchen")]
    [EndpointSummary("Open orders for the staff's board")]
    [EndpointDescription("Every order neither closed nor cancelled, oldest first, with its dishes, its guests and whether the kitchen is late with it.")]
    [ProducesResponseType(typeof(ApiResponse<OrderBoardDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> GetBoard([FromQuery] Guid restaurantId, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new GetOrderBoardQuery(restaurantId), ct)));

    // GET /api/v1/orders/{id}
    [HttpGet("{id:guid}")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [ProducesResponseType(typeof(ApiResponse<OrderDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetById(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new GetOrderByIdQuery(id), ct);
            return result is null
                ? NotFoundResponse($"Order {id} not found.")
                : OkData(result);
        });

    // GET /api/v1/orders/{id}/tracking
    [HttpGet("{id:guid}/tracking")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EndpointSummary("Follow an order from the table")]
    [EndpointDescription(
        "Current status, when each status was first reached and the kitchen's estimate. Guests read " +
        "orders of their own table only; live changes arrive on /ws/order-tracking as OrderStatusChanged " +
        "and OrderEstimateChanged after JoinTableAsync.")]
    [ProducesResponseType(typeof(ApiResponse<OrderTrackingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetTracking(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new GetOrderTrackingQuery(id), ct);
            return result is null
                ? NotFoundResponse($"Order {id} not found.")
                : OkData(result);
        });

    // PUT /api/v1/orders/{id}/push-subscription
    [HttpPut("{id:guid}/push-subscription")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EndpointSummary("Notify this browser when the order is ready")]
    [EndpointDescription(
        "Takes the browser's PushSubscription (endpoint and keys). Sending the same endpoint again " +
        "replaces its keys. The subscription is dropped once the order is ready, served or cancelled.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> SubscribeToReady(Guid id, [FromBody] PushSubscriptionRequest req, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new SubscribeToOrderReadyCommand(
                id, req.Endpoint, req.Keys?.P256dh ?? string.Empty, req.Keys?.Auth ?? string.Empty, req.Language), ct);
            return NoContent();
        });

    // DELETE /api/v1/orders/{id}/push-subscription?endpoint=...
    [HttpDelete("{id:guid}/push-subscription")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EndpointSummary("Stop notifying this browser about the order")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> UnsubscribeFromReady(Guid id, [FromQuery] string endpoint, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new UnsubscribeFromOrderReadyCommand(id, endpoint), ct);
            return NoContent();
        });

    // PATCH /api/v1/orders/{id}/status
    [HttpPatch("{id:guid}/status")]
    [Authorize(Roles = "Admin,Owner,Manager,Waiter,Kitchen")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> UpdateStatus(
        Guid id,
        [FromBody] UpdateStatusRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            // The same people as the cancel endpoint: a status change is not a way around it.
            if (req.Status == OrderStatus.Cancelled
                && !User.IsInRole("Admin") && !User.IsInRole("Owner") && !User.IsInRole("Manager"))
                return Forbid();

            await Mediator.Send(new UpdateOrderStatusCommand(id, req.Status, req.Note), ct);
            return NoContent();
        });

    // POST /api/v1/orders/{id}/recall
    [HttpPost("{id:guid}/recall")]
    [Authorize(Roles = "Admin,Owner,Manager,Kitchen")]
    [EndpointSummary("Take a ready order back to the kitchen")]
    [EndpointDescription("Within two minutes of being marked ready, and only while nobody has served it.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Recall(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new RecallOrderCommand(id), ct);
            return NoContent();
        });

    // POST /api/v1/orders/{id}/items
    [HttpPost("{id:guid}/items")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> AddItem(
        Guid id,
        [FromBody] AddItemRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new AddItemToOrderCommand(id, req.ProductId, req.Quantity, req.Notes, req.OptionIds), ct);
            return NoContent();
        });

    // DELETE /api/v1/orders/{id}/items/{itemId}
    [HttpDelete("{id:guid}/items/{itemId:guid}")]
    [Authorize(Roles = "Admin,Owner,Manager,Waiter")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> RemoveItem(Guid id, Guid itemId, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new RemoveOrderItemCommand(id, itemId), ct);
            return NoContent();
        });

    // POST /api/v1/orders/{id}/cancel
    [HttpPost("{id:guid}/cancel")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Cancel(
        Guid id,
        [FromBody] CancelOrderRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new CancelOrderCommand(id, req.Reason), ct);
            return NoContent();
        });

    // POST /api/v1/orders/{id}/rating
    [HttpPost("{id:guid}/rating")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> RateOrder(Guid id, [FromBody] RateOrderRequest req, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new RateOrderCommand(id, req.Food, req.Speed, req.Service, req.Comment), ct);
            return NoContent();
        });

    // ── Request DTOs ─────────────────────────────────────────────────────────

    public sealed record OrderItemRequest(
        Guid ProductId,
        int Quantity,
        string? Notes = null,
        IReadOnlyList<Guid>? OptionIds = null);

    public sealed record CreateOrderRequest(
        Guid TableId,
        Guid? CustomerId,
        IReadOnlyList<OrderItemRequest> Items,
        string? Notes,
        OrderSource Source,
        int? RedeemedPoints = null,
        Guid? RequestId = null);

    public sealed record UpdateStatusRequest(OrderStatus Status, string? Note);
    public sealed record AddItemRequest(Guid ProductId, int Quantity, string? Notes, IReadOnlyList<Guid>? OptionIds = null);
    public sealed record CancelOrderRequest(string Reason);
    public sealed record RateOrderRequest(int Food, int Speed, int Service, string? Comment);

    // The shape of PushSubscription.toJSON() in the browser, plus the app's language.
    public sealed record PushSubscriptionRequest(string Endpoint, PushSubscriptionKeys? Keys, string? Language);
    public sealed record PushSubscriptionKeys(string P256dh, string Auth);
}
