using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RushOrder.API.Common;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Security;
using RushOrder.Application.Orders.DTOs;
using RushOrder.Application.Orders.Queries;
using RushOrder.Application.Payments.Commands;
using RushOrder.Application.Payments.DTOs;
using RushOrder.Application.Payments.Queries;
using RushOrder.Application.Tables.Commands;
using RushOrder.Application.Tables.DTOs;
using RushOrder.Application.TableServiceRequests.DTOs;
using RushOrder.Application.TableServiceRequests.Queries;
using RushOrder.Application.Tables.Queries;
using RushOrder.Domain.Enums;

namespace RushOrder.API.Controllers;

[Route("api/v1/tables")]
public sealed class TablesController : ApiController
{
    private readonly IQrCodeImageService _qrImageService;

    public TablesController(IQrCodeImageService qrImageService)
        => _qrImageService = qrImageService;

    // GET /api/v1/tables?restaurantId=...
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<TableDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> GetTables([FromQuery] Guid restaurantId, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new GetTablesQuery(restaurantId), ct);
            return OkData(result);
        });

    // GET /api/v1/tables/floorplan?restaurantId=...
    [HttpGet("floorplan")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<TableFloorPlanDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> GetFloorPlan([FromQuery] Guid restaurantId, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new GetTableFloorPlanQuery(restaurantId), ct);
            return OkData(result);
        });

    // GET /api/v1/tables/{id}/summary
    [HttpGet("{id:guid}/summary")]
    [EndpointSummary("What staff see about one table")]
    [EndpointDescription("Guests, since when they sit, their waiter, whether they asked for the bill and the unpaid rounds with every dish.")]
    [ProducesResponseType(typeof(ApiResponse<TableSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetSummary(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new GetTableSummaryQuery(id), ct)));

    // POST /api/v1/tables/{id}/open
    [HttpPost("{id:guid}/open")]
    [EndpointSummary("Seat guests at a free or reserved table")]
    [EndpointDescription("The signed-in staff member becomes the table's waiter. A booking holding the table is marked seated. Refused with table_not_free otherwise.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Open(Guid id, [FromBody] OpenTableRequest req, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new OpenTableCommand(id, req.GuestCount), ct);
            return NoContent();
        });

    // POST /api/v1/tables/{id}/clean
    [HttpPost("{id:guid}/clean")]
    [EndpointSummary("Mark a table clean")]
    [EndpointDescription("A table waiting to be cleaned becomes free. Refused with table_not_cleaning otherwise.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> MarkClean(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new MarkTableCleanCommand(id), ct);
            return NoContent();
        });

    // POST /api/v1/tables/{id}/move
    [HttpPost("{id:guid}/move")]
    [EndpointSummary("Move the guests of a table to a free one")]
    [EndpointDescription("Unpaid orders and open service requests follow the guests; the table they leave is marked for cleaning.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Move(Guid id, [FromBody] MoveTableRequest req, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new MoveTableCommand(id, req.TargetTableId), ct);
            return NoContent();
        });

    // PUT /api/v1/tables/layout
    [HttpPut("layout")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [EndpointSummary("Save the floor plan")]
    [EndpointDescription("Position, size and shape of several tables, saved together or not at all.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> SaveLayout([FromBody] SaveLayoutRequest req, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new SaveFloorPlanLayoutCommand(
                req.RestaurantId,
                req.Tables.Select(t => new TableLayoutInput(t.Id, t.X, t.Y, t.Width, t.Height, t.Shape)).ToList()), ct);
            return NoContent();
        });

    // GET /api/v1/tables/{id}/orders/active
    // The table's open bill, one order per round. Guests read it with their table session to
    // tell a first order from another round.
    [HttpGet("{id:guid}/orders/active")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<TableOrderDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetActiveOrders(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new GetActiveOrdersByTableQuery(id), ct);
            return OkData(result);
        });

    // GET /api/v1/tables/{id}/bill
    [HttpGet("{id:guid}/bill")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EndpointSummary("The table's bill")]
    [EndpointDescription(
        "Unpaid rounds of the table with every dish, what is paid and what other guests are paying " +
        "right now. Guests read it again whenever BillUpdated arrives on the table group.")]
    [ProducesResponseType(typeof(ApiResponse<TableBillDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetBill(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new GetTableBillQuery(id), ct)));

    // POST /api/v1/tables/{id}/bill/payments
    [HttpPost("{id:guid}/bill/payments")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EndpointSummary("Start paying part of the table's bill")]
    [EndpointDescription(
        "Reserves the guest's part (the whole bill, an equal share or some dishes) and opens a Stripe " +
        "PaymentIntent for it plus the tip. Refused with an error code in errors[0] when the part is " +
        "no longer available or its amount differs from expectedAmount.")]
    [ProducesResponseType(typeof(ApiResponse<BillPaymentStartedDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> StartBillPayment(Guid id, [FromBody] StartBillPaymentRequest req, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new StartBillPaymentCommand(
            id, req.Mode, req.SplitParts, req.OrderItemIds, req.TipAmount, req.ExpectedAmount, req.Method), ct)));

    // POST /api/v1/tables/{id}/bill/close
    [HttpPost("{id:guid}/bill/close")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EndpointSummary("Close a bill with nothing to pay")]
    [EndpointDescription(
        "For a bill whose rounds add up to 0, which no card payment can settle: every order is paid " +
        "without recording a payment, as at the till. Refused with bill.amount_changed when there is " +
        "something to pay and bill.empty when there is no open round.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> CloseEmptyBill(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new CloseEmptyBillCommand(id), ct);
            return NoContent();
        });

    // POST /api/v1/tables/{id}/bill/till-payments
    [HttpPost("{id:guid}/bill/till-payments")]
    [Authorize(Roles = "Admin,Owner,Manager,Waiter")]
    [EndpointSummary("Take a payment at the till")]
    [EndpointDescription(
        "Cash, or a card charged on the restaurant's own terminal: the whole bill, an equal share or " +
        "some dishes, plus the tip. Paying the last part pays every order, closes the bill request and " +
        "leaves the table for cleaning. The same requestId never charges twice.")]
    [ProducesResponseType(typeof(ApiResponse<TillPaymentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> TakeTillPayment(Guid id, [FromBody] TillPaymentRequest req, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new TakeTillPaymentCommand(
            id, req.RequestId, req.Mode, req.SplitParts, req.OrderItemIds, req.TipAmount, req.ExpectedAmount, req.Method), ct)));

    // GET /api/v1/tables/{id}/service-requests
    [HttpGet("{id:guid}/service-requests")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EndpointSummary("The table's open service requests")]
    [EndpointDescription(
        "Pending and acknowledged requests of one table. Guests read their own table to show whether " +
        "the waiter was called and whether someone has seen it.")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<TableServiceRequestDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetOpenServiceRequests(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
            OkData(await Mediator.Send(new GetOpenTableServiceRequestsForTableQuery(id), ct)));

    // POST /api/v1/tables
    [HttpPost]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(typeof(ApiResponse<CreateTableResult>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> CreateTable([FromBody] CreateTableRequest req, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new CreateTableCommand(
                req.RestaurantId, req.Name, req.Capacity, req.Zone,
                req.PositionX, req.PositionY), ct);
            return CreatedData(result, $"/api/v1/tables/{result.TableId}");
        });

    // PUT /api/v1/tables/{id}
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> UpdateTable(
        Guid id,
        [FromBody] UpdateTableRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new UpdateTableCommand(
                id, req.Name, req.Capacity, req.Zone, req.PositionX, req.PositionY), ct);
            return NoContent();
        });

    // DELETE /api/v1/tables/{id}
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin,Owner")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> DeleteTable(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new DeleteTableCommand(id), ct);
            return NoContent();
        });

    // GET /api/v1/tables/{id}/qr  — returns PNG image
    [HttpGet("{id:guid}/qr")]
    [ProducesResponseType(typeof(byte[]), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetQrCode(Guid id, CancellationToken ct)
    {
        var table = await Mediator.Send(new GetTableByIdQuery(id), ct);
        if (table is null) return NotFoundResponse($"Table {id} not found.");

        var png = _qrImageService.GeneratePng(table.QrUrl);
        return File(png, "image/png", $"table-{table.Name}-qr.png");
    }

    // POST /api/v1/tables/{id}/regenerate-qr
    [HttpPost("{id:guid}/regenerate-qr")]
    [Authorize(Roles = "Admin,Owner")]
    [ProducesResponseType(typeof(ApiResponse<RegenerateQrResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> RegenerateQr(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new RegenerateQrCommand(id), ct);
            return OkData(result);
        });

    // ── Request DTOs ─────────────────────────────────────────────────────────

    public sealed record CreateTableRequest(
        Guid RestaurantId,
        string Name,
        int Capacity,
        string? Zone = null,
        double? PositionX = null,
        double? PositionY = null);

    public sealed record OpenTableRequest(int GuestCount);

    public sealed record MoveTableRequest(Guid TargetTableId);

    public sealed record TableLayoutRequest(Guid Id, double X, double Y, double Width, double Height, TableShape Shape);

    public sealed record SaveLayoutRequest(Guid RestaurantId, IReadOnlyList<TableLayoutRequest> Tables);

    public sealed record UpdateTableRequest(
        string? Name,
        int? Capacity,
        string? Zone,
        double? PositionX,
        double? PositionY);
}

public record TillPaymentRequest(
    Guid RequestId,
    BillSplitMode Mode,
    int? SplitParts,
    IReadOnlyList<Guid>? OrderItemIds,
    decimal TipAmount,
    decimal ExpectedAmount,
    PaymentMethod Method);

public record StartBillPaymentRequest(
    BillSplitMode Mode,
    int? SplitParts,
    IReadOnlyList<Guid>? OrderItemIds,
    decimal TipAmount,
    decimal ExpectedAmount,
    PaymentMethod Method);
