using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RushOrder.API.Common;
using RushOrder.Application.Menu.DTOs;
using RushOrder.Application.Promotions.Commands;
using RushOrder.Application.Promotions.Queries;
using RushOrder.Application.Restaurants;
using RushOrder.Application.Restaurants.Commands;
using RushOrder.Application.Restaurants.DTOs;
using RushOrder.Application.Restaurants.Queries;

namespace RushOrder.API.Controllers;

[Route("api/v1/restaurants")]
public sealed class RestaurantsController : ApiController
{
    // GET /api/v1/restaurants — returns only the restaurants for the current tenant (EF query filter)
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<RestaurantDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> GetRestaurants(CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new GetRestaurantsQuery(), ct);
            return OkData(result);
        });

    // POST /api/v1/restaurants
    [HttpPost]
    [Authorize(Roles = "Admin,Owner")]
    [ProducesResponseType(typeof(ApiResponse<Guid>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> CreateRestaurant(
        [FromBody] CreateRestaurantRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var id = await Mediator.Send(new CreateRestaurantCommand(
                req.Name, req.Address, req.Phone, req.Email,
                req.TaxRate, req.Timezone, req.Currency), ct);
            return CreatedData(id, $"/api/v1/restaurants/{id}");
        });

    // PUT /api/v1/restaurants/{id}
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Owner")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> UpdateRestaurant(
        Guid id,
        [FromBody] UpdateRestaurantRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new UpdateRestaurantCommand(
                id, req.Name, req.Address, req.Phone, req.Email,
                req.LogoUrl, req.CoverUrl, req.Description), ct);
            return NoContent();
        });

    // PATCH /api/v1/restaurants/{id}/settings
    [HttpPatch("{id:guid}/settings")]
    [Authorize(Roles = "Admin,Owner")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> UpdateSettings(
        Guid id,
        [FromBody] UpdateRestaurantSettingsRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new UpdateRestaurantSettingsCommand(
                id,
                req.OnlineOrderingEnabled,
                req.TableOrderingEnabled,
                req.ReservationsEnabled,
                req.MaxReservationPartySize,
                req.ReservationSlotMinutes,
                req.OpeningTime,
                req.ClosingTime,
                req.AutoConfirmOrders,
                req.PrintReceiptByDefault,
                req.KitchenDisplayEnabled,
                req.KitchenOpeningTime,
                req.KitchenClosingTime,
                req.DinnerStartsAt), ct);
            return NoContent();
        });

    // GET /api/v1/restaurants/{id}/fiscal
    [HttpGet("{id:guid}/fiscal")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [EndpointSummary("Who issues the restaurant's tickets")]
    [ProducesResponseType(typeof(ApiResponse<FiscalDataDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetFiscalData(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new GetFiscalDataQuery(id), ct)));

    // PUT /api/v1/restaurants/{id}/fiscal
    [HttpPut("{id:guid}/fiscal")]
    [Authorize(Roles = "Admin,Owner")]
    [EndpointSummary("Set who issues the restaurant's tickets")]
    [EndpointDescription("Once complete, every charge gets a numbered ticket.")]
    [ProducesResponseType(typeof(ApiResponse<FiscalDataDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> UpdateFiscalData(Guid id, [FromBody] UpdateFiscalDataRequest req, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(
            new UpdateFiscalDataCommand(id, req.LegalName, req.TaxId, req.FiscalAddress), ct)));

    // ── Promotions ───────────────────────────────────────────────────────────
    // Free-text promotions (name + description), no product/category association or
    // discount rules yet — see Promotion.cs for the design-decision note.

    // GET /api/v1/restaurants/{restaurantId}/promotions
    [HttpGet("{restaurantId:guid}/promotions")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<PromotionDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> GetActivePromotions(Guid restaurantId, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new GetActivePromotionsQuery(restaurantId), ct);
            return OkData(result);
        });

    // POST /api/v1/restaurants/{restaurantId}/promotions
    [HttpPost("{restaurantId:guid}/promotions")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(typeof(ApiResponse<Guid>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> CreatePromotion(
        Guid restaurantId,
        [FromBody] CreatePromotionRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var id = await Mediator.Send(new CreatePromotionCommand(
                restaurantId, req.Name, req.Description, req.StartDate, req.EndDate), ct);
            return CreatedData(id, $"/api/v1/restaurants/{restaurantId}/promotions/{id}");
        });

    // ── Request DTOs ─────────────────────────────────────────────────────────

    public sealed record UpdateFiscalDataRequest(string LegalName, string TaxId, string FiscalAddress);

    public sealed record CreateRestaurantRequest(
        string Name,
        string Address,
        string Phone,
        string Email,
        decimal TaxRate = 0.21m,
        string Timezone = "Europe/Madrid",
        string Currency = "EUR");

    public sealed record UpdateRestaurantRequest(
        string Name,
        string Address,
        string Phone,
        string Email,
        string? LogoUrl = null,
        string? CoverUrl = null,
        string? Description = null);

    public sealed record UpdateRestaurantSettingsRequest(
        bool OnlineOrderingEnabled,
        bool TableOrderingEnabled,
        bool ReservationsEnabled,
        int MaxReservationPartySize,
        int ReservationSlotMinutes,
        string OpeningTime,
        string ClosingTime,
        bool AutoConfirmOrders,
        bool PrintReceiptByDefault,
        bool KitchenDisplayEnabled,
        string? KitchenOpeningTime = null,
        string? KitchenClosingTime = null,
        string? DinnerStartsAt = null);

    public sealed record CreatePromotionRequest(
        string Name,
        string? Description,
        DateTimeOffset StartDate,
        DateTimeOffset EndDate);
}
