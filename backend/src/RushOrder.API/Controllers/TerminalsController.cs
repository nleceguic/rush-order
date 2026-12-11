using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RushOrder.API.Common;
using RushOrder.Application.Terminals.Commands;
using RushOrder.Application.Terminals.DTOs;
using RushOrder.Application.Terminals.Queries;

namespace RushOrder.API.Controllers;

// Pairing shared devices. The token returned at pairing goes in the X-Terminal-Token header of
// GET /api/v1/auth/terminal/staff and POST /api/v1/auth/pin-login; it is shown only once.
[Route("api/v1/terminals")]
[Authorize(Roles = PairingRoles)]
public sealed class TerminalsController : ApiController
{
    private const string PairingRoles = "Owner,Manager";

    // POST /api/v1/terminals
    [HttpPost]
    [EndpointSummary("Pair a terminal")]
    [EndpointDescription(
        "Registers a shared device for a restaurant and returns its token. Store it on the device: " +
        "it cannot be read again, only revoked.")]
    [ProducesResponseType(typeof(ApiResponse<PairedTerminalDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> Pair([FromBody] PairTerminalRequest req, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new PairTerminalCommand(req.RestaurantId, req.Name), ct);
            return CreatedData(result, $"/api/v1/terminals/{result.Terminal.Id}");
        });

    // GET /api/v1/terminals?restaurantId=...
    [HttpGet]
    [EndpointSummary("List a restaurant's terminals")]
    [EndpointDescription("Active and revoked terminals, oldest first. Tokens are never returned here.")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<TerminalDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> List([FromQuery] Guid restaurantId, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new GetTerminalsQuery(restaurantId), ct)));

    // PATCH /api/v1/terminals/{id}
    [HttpPatch("{id:guid}")]
    [EndpointSummary("Rename a terminal")]
    [ProducesResponseType(typeof(ApiResponse<TerminalDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Rename(Guid id, [FromBody] RenameTerminalRequest req, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new RenameTerminalCommand(id, req.Name), ct)));

    // POST /api/v1/terminals/{id}/revoke
    [HttpPost("{id:guid}/revoke")]
    [EndpointSummary("Revoke a terminal")]
    [EndpointDescription("Its token stops working at once. Sessions already signed in on it are not ended.")]
    [ProducesResponseType(typeof(ApiResponse<TerminalDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Revoke(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new RevokeTerminalCommand(id), ct)));

    public sealed record RenameTerminalRequest(string Name);

    public sealed record PairTerminalRequest(Guid RestaurantId, string Name);
}
