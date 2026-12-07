using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RushOrder.API.Common;
using RushOrder.Application.Common.Security;
using RushOrder.Application.TableServiceRequests.Commands;
using RushOrder.Application.TableServiceRequests.DTOs;
using RushOrder.Application.TableServiceRequests.Queries;
using RushOrder.Domain.Enums;

namespace RushOrder.API.Controllers;

// Guests calling the waiter or asking for the bill, and staff handling it. Staff hear about
// changes on RestaurantHub, guests on OrderTrackingHub after JoinTableAsync; both receive
// ServiceRequestCreated and ServiceRequestUpdated with a TableServiceRequestDto.
[Route("api/v1/service-requests")]
public sealed class ServiceRequestsController : ApiController
{
    private const string StaffRoles = "Admin,Owner,Manager,Waiter";

    // POST /api/v1/service-requests
    [HttpPost]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EndpointSummary("Call the waiter or ask for the bill")]
    [EndpointDescription(
        "A guest may only create a request for the table of their session token. If the table already " +
        "has an open request of the same type, that request is returned with 200 instead of creating another.")]
    [ProducesResponseType(typeof(ApiResponse<TableServiceRequestDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<TableServiceRequestDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> Create([FromBody] CreateServiceRequestRequest req, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new CreateTableServiceRequestCommand(req.TableId, req.Type), ct);
            return result.Created
                ? CreatedData(result.Request, $"/api/v1/service-requests/{result.Request.Id}")
                : OkData(result.Request);
        });

    // GET /api/v1/service-requests?restaurantId=...
    [HttpGet]
    [Authorize(Roles = StaffRoles)]
    [EndpointSummary("List the restaurant's open service requests")]
    [EndpointDescription("Pending and acknowledged requests, oldest first. Resolved ones are left out.")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<TableServiceRequestDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> GetOpen([FromQuery] Guid restaurantId, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new GetOpenTableServiceRequestsQuery(restaurantId), ct);
            return OkData(result);
        });

    // POST /api/v1/service-requests/{id}/acknowledge
    [HttpPost("{id:guid}/acknowledge")]
    [Authorize(Roles = StaffRoles)]
    [EndpointSummary("Acknowledge a service request")]
    [EndpointDescription("Tells the table someone has seen the request. Only pending requests can be acknowledged.")]
    [ProducesResponseType(typeof(ApiResponse<TableServiceRequestDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Acknowledge(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
            OkData(await Mediator.Send(new AcknowledgeTableServiceRequestCommand(id), ct)));

    // POST /api/v1/service-requests/{id}/resolve
    [HttpPost("{id:guid}/resolve")]
    [Authorize(Roles = StaffRoles)]
    [EndpointSummary("Resolve a service request")]
    [EndpointDescription(
        "Closes a pending or acknowledged request. Paying the last unpaid order of a table resolves " +
        "its bill request automatically.")]
    [ProducesResponseType(typeof(ApiResponse<TableServiceRequestDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Resolve(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
            OkData(await Mediator.Send(new ResolveTableServiceRequestCommand(id), ct)));

    public sealed record CreateServiceRequestRequest(Guid TableId, TableServiceRequestType Type);
}
