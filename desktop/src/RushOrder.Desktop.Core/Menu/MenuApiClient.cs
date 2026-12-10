using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Menu;

public sealed record CategoryDto(Guid Id, Guid RestaurantId, string Name, string? Description, string? ImageUrl, int SortOrder);

public sealed record ProductSummaryDto(
    Guid Id,
    Guid CategoryId,
    string Name,
    string? Description,
    decimal Price,
    string Currency,
    string? ImageUrl,
    bool IsAvailable,
    int SortOrder,
    int PreparationMinutes);

public sealed class MenuApiClient : ApiClientBase
{
    public MenuApiClient(HttpClient http, ILogger<MenuApiClient> logger) : base(http, logger) { }

    public Task<Result<IReadOnlyList<CategoryDto>>> GetCategoriesAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<CategoryDto>>(Uri("api/v1/menu/categories", ("restaurantId", restaurantId)), ct);

    public Task<Result<IReadOnlyList<ProductSummaryDto>>> GetProductsAsync(
        Guid? restaurantId, Guid? categoryId = null, int page = 1, int pageSize = 100, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ProductSummaryDto>>(
            Uri("api/v1/menu/products",
                ("restaurantId", restaurantId), ("categoryId", categoryId), ("page", page), ("pageSize", pageSize)),
            ct);

    /// <summary>Flips the product's availability and returns the new value.</summary>
    public Task<Result<bool>> ToggleAvailabilityAsync(Guid productId, CancellationToken ct = default) =>
        SendAsync<bool>(HttpMethod.Patch, $"api/v1/menu/products/{productId}/availability", null, ct);
}
