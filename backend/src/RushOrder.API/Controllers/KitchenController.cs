using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RushOrder.API.Common;
using RushOrder.Application.Kitchen;

namespace RushOrder.API.Controllers;

[Route("api/v1/restaurants/{restaurantId:guid}/kitchen")]
[Authorize(Roles = "Admin,Owner,Manager,Waiter,Kitchen")]
public sealed class KitchenController : ApiController
{
    // GET /api/v1/restaurants/{restaurantId}/kitchen
    [HttpGet]
    [EndpointSummary("What a kitchen screen shows")]
    [EndpointDescription(
        "The orders the kitchen still owes, oldest first, with the menu category of every dish; today's average " +
        "time; the stations; and the orders marked ready in the last two minutes, which can still be recalled.")]
    [ProducesResponseType(typeof(ApiResponse<KitchenDisplayDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetDisplay(Guid restaurantId, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new GetKitchenDisplayQuery(restaurantId), ct)));

    // GET /api/v1/restaurants/{restaurantId}/kitchen/settings
    [HttpGet("settings")]
    [ProducesResponseType(typeof(ApiResponse<KitchenSettingsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetSettings(Guid restaurantId, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new GetKitchenSettingsQuery(restaurantId), ct)));

    // PUT /api/v1/restaurants/{restaurantId}/kitchen/settings
    [HttpPut("settings")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [EndpointSummary("Replace the waiting thresholds and the kitchen stations")]
    [ProducesResponseType(typeof(ApiResponse<KitchenSettingsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> UpdateSettings(
        Guid restaurantId, [FromBody] UpdateKitchenSettingsRequest req, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(
            new UpdateKitchenSettingsCommand(restaurantId, req.WarnAfterMinutes, req.LateAfterMinutes, req.Stations), ct)));

    public sealed record UpdateKitchenSettingsRequest(
        int WarnAfterMinutes, int LateAfterMinutes, IReadOnlyList<KitchenStationInput> Stations);
}
