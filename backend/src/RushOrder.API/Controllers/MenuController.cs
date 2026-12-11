using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RushOrder.API.Common;
using RushOrder.Application.Categories.Commands;
using RushOrder.Application.Categories.DTOs;
using RushOrder.Application.Categories.Queries;
using RushOrder.Application.Menu.Commands;
using RushOrder.Application.Menu.DTOs;
using RushOrder.Application.Menu.Queries;
using RushOrder.Application.Products.Commands;
using RushOrder.Application.Products.DTOs;
using RushOrder.Application.Products.Queries;

namespace RushOrder.API.Controllers;

[Route("api/v1/menu")]
public sealed class MenuController : ApiController
{
    // ── Public menu ───────────────────────────────────────────────────────────

    // GET /api/v1/menu/public/{qrToken}
    [HttpGet("public/{qrToken}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<PublicMenuDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPublicMenu(string qrToken, CancellationToken ct)
    {
        var result = await Mediator.Send(new GetPublicMenuQuery(qrToken), ct);
        if (result is null) return NotFound();

        // The server caches it and drops that copy when the menu changes; a copy kept by the
        // browser would still be served after it was told to read the menu again.
        Response.Headers.CacheControl = "no-cache";
        return OkData(result);
    }

    // ── Categories ────────────────────────────────────────────────────────────

    // GET /api/v1/menu/categories?restaurantId=...
    [HttpGet("categories")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<CategoryDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> GetCategories([FromQuery] Guid restaurantId, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(new GetCategoriesQuery(restaurantId), ct);
            return OkData(result);
        });

    // POST /api/v1/menu/categories
    [HttpPost("categories")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(typeof(ApiResponse<Guid>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> CreateCategory(
        [FromBody] CreateCategoryRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var id = await Mediator.Send(
                new CreateCategoryCommand(req.RestaurantId, req.Name, req.Description, req.ImageUrl, req.SortOrder), ct);
            return CreatedData(id, $"/api/v1/menu/categories/{id}");
        });

    // PUT /api/v1/menu/categories/{id}
    [HttpPut("categories/{id:guid}")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> UpdateCategory(
        Guid id,
        [FromBody] UpdateCategoryRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(
                new UpdateCategoryCommand(id, req.Name, req.Description, req.ImageUrl, req.SortOrder, req.IsHidden), ct);
            return NoContent();
        });

    // PUT /api/v1/menu/categories/order
    [HttpPut("categories/order")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> ReorderCategories(
        [FromBody] IReadOnlyList<CategorySortItem> items,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new ReorderCategoriesCommand(items), ct);
            return NoContent();
        });

    // DELETE /api/v1/menu/categories/{id}
    [HttpDelete("categories/{id:guid}")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> DeleteCategory(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new DeleteCategoryCommand(id), ct);
            return NoContent();
        });

    // ── Products ──────────────────────────────────────────────────────────────

    // GET /api/v1/menu/products?restaurantId=...&categoryId=...&page=1&pageSize=20
    [HttpGet("products")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ProductSummaryDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> GetProducts(
        [FromQuery] Guid restaurantId,
        [FromQuery] Guid? categoryId,
        [FromQuery] bool? onlyAvailable,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(
                new GetProductsQuery(restaurantId, categoryId, onlyAvailable, page, pageSize), ct);
            return OkPaged(result);
        });

    // GET /api/v1/menu/products/details?restaurantId=...
    [HttpGet("products/details")]
    [Authorize(Roles = "Admin,Owner,Manager,Waiter,Kitchen")]
    [EndpointSummary("Every product with its options")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ProductDetailDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> GetProductDetails([FromQuery] Guid restaurantId, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new GetProductDetailsQuery(restaurantId), ct)));

    // GET /api/v1/menu/products/{id}
    [HttpGet("products/{id:guid}")]
    [EndpointSummary("One product with its options")]
    [ProducesResponseType(typeof(ApiResponse<ProductDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetProduct(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () => await Mediator.Send(new GetProductByIdQuery(id), ct) is { } product
            ? OkData(product)
            : NotFoundResponse($"Product {id} not found."));

    // POST /api/v1/menu/products
    [HttpPost("products")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(typeof(ApiResponse<Guid>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> CreateProduct(
        [FromBody] CreateProductRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var id = await Mediator.Send(new CreateProductCommand(
                req.CategoryId, req.Name, req.Description, req.Price,
                req.ImageUrl, req.Allergens ?? [], req.Tags ?? [],
                req.PreparationMinutes), ct);
            return CreatedData(id, $"/api/v1/menu/products/{id}");
        });

    // PUT /api/v1/menu/products/{id}
    [HttpPut("products/{id:guid}")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> UpdateProduct(
        Guid id,
        [FromBody] UpdateProductRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new UpdateProductCommand(
                id, req.Name, req.Description, req.Price,
                req.ImageUrl, req.Allergens, req.Tags,
                req.PreparationMinutes, req.SortOrder, req.CategoryId), ct);
            return NoContent();
        });

    // POST /api/v1/menu/products/{id}/duplicate
    [HttpPost("products/{id:guid}/duplicate")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(typeof(ApiResponse<Guid>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> DuplicateProduct(
        Guid id,
        [FromBody] DuplicateProductRequest req,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var copy = await Mediator.Send(new DuplicateProductCommand(id, req.Name), ct);
            return CreatedData(copy, $"/api/v1/menu/products/{copy}");
        });

    // POST /api/v1/menu/images
    [HttpPost("images")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [RequestSizeLimit(UploadMenuImageCommandHandler.MaxBytes + 64 * 1024)]
    [EndpointSummary("Uploads a dish photo and returns its path on this API")]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> UploadImage(IFormFile file, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            using var content = new MemoryStream();
            await file.CopyToAsync(content, ct);
            var path = await Mediator.Send(new UploadMenuImageCommand(content.ToArray()), ct);
            return CreatedData(path, path);
        });

    // PATCH /api/v1/menu/products/{id}/availability?isAvailable=...
    // Without isAvailable it flips the current value.
    [HttpPatch("products/{id:guid}/availability")]
    [Authorize(Roles = "Admin,Owner,Manager,Waiter")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> ToggleAvailability(
        Guid id, [FromQuery] bool? isAvailable, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            return OkData(await Mediator.Send(new ToggleProductAvailabilityCommand(id, isAvailable), ct));
        });

    // PUT /api/v1/menu/products/{id}/stock
    [HttpPut("products/{id:guid}/stock")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(typeof(ApiResponse<UpdateStockResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> UpdateStock(Guid id, [FromBody] UpdateStockRequest req, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new UpdateStockCommand(id, req.Quantity), ct)));

    // PUT /api/v1/menu/products/{id}/options
    [HttpPut("products/{id:guid}/options")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> SetProductOptions(
        Guid id,
        [FromBody] IReadOnlyList<ProductOptionGroupInput> groups,
        CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new SetProductOptionGroupsCommand(id, groups), ct);
            return NoContent();
        });

    // DELETE /api/v1/menu/products/{id}
    [HttpDelete("products/{id:guid}")]
    [Authorize(Roles = "Admin,Owner,Manager")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> DeleteProduct(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new DeleteProductCommand(id), ct);
            return NoContent();
        });

    // ── Request DTOs ─────────────────────────────────────────────────────────

    public sealed record UpdateStockRequest(int? Quantity);

    public sealed record DuplicateProductRequest(string Name);

    public sealed record CreateCategoryRequest(
        Guid RestaurantId,
        string Name,
        string? Description,
        string? ImageUrl,
        int SortOrder = 0);

    public sealed record UpdateCategoryRequest(
        string? Name,
        string? Description,
        string? ImageUrl,
        int? SortOrder,
        bool? IsHidden = null);

    public sealed record CreateProductRequest(
        Guid CategoryId,
        string Name,
        string? Description,
        decimal Price,
        string? ImageUrl,
        IReadOnlyList<string>? Allergens,
        IReadOnlyList<string>? Tags,
        int PreparationMinutes = 10);

    public sealed record UpdateProductRequest(
        string? Name,
        string? Description,
        decimal? Price,
        string? ImageUrl,
        IReadOnlyList<string>? Allergens,
        IReadOnlyList<string>? Tags,
        int? PreparationMinutes,
        int? SortOrder,
        Guid? CategoryId = null);
}
