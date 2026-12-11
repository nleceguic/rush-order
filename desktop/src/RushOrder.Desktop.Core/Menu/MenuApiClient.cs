using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Menu;

public sealed record CategoryDto(Guid Id, Guid RestaurantId, string Name, string? Description, string? ImageUrl, int SortOrder, bool IsHidden);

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
    int PreparationMinutes,
    IReadOnlyList<string> Tags,
    bool StockTracking,
    int? StockQuantity);

public sealed record ProductOptionDto(Guid Id, string Name, decimal Supplement, bool IsAvailable);

/// <param name="Selection">"single" or "multiple".</param>
public sealed record ProductOptionGroupDto(
    Guid Id, string Name, string Selection, bool Required, int? MaxSelections, IReadOnlyList<ProductOptionDto> Options);

public sealed record ProductDetailDto(
    Guid Id,
    Guid CategoryId,
    string Name,
    string? Description,
    decimal Price,
    string? ImageUrl,
    IReadOnlyList<string> Allergens,
    IReadOnlyList<string> Tags,
    bool IsAvailable,
    IReadOnlyList<ProductOptionGroupDto> OptionGroups);

/// <summary>A dish as staff write it. An empty <see cref="Description"/> or <see cref="ImageUrl"/>
/// takes the old one off.</summary>
public sealed record ProductInput(
    Guid CategoryId, string Name, string Description, decimal Price, string ImageUrl,
    IReadOnlyList<string> Allergens, IReadOnlyList<string> Tags);

/// <param name="Id">Null for an option that does not exist yet.</param>
public sealed record ProductOptionInput(Guid? Id, string Name, decimal Supplement, bool IsAvailable);

/// <param name="Id">Null for a group that does not exist yet.</param>
/// <param name="Selection">"single" or "multiple".</param>
public sealed record ProductOptionGroupInput(
    Guid? Id, string Name, string Selection, bool Required, int? MaxSelections, IReadOnlyList<ProductOptionInput> Options);

/// <param name="CurrentQuantity">Null when the dish's stock is not counted.</param>
public sealed record StockResultDto(int? CurrentQuantity, bool IsAvailable);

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

    /// <summary>One product with the options a guest can pick.</summary>
    public Task<Result<ProductDetailDto>> GetProductAsync(Guid productId, CancellationToken ct = default) =>
        GetAsync<ProductDetailDto>($"api/v1/menu/products/{productId}", ct);

    /// <summary>Every dish with its options, in one go.</summary>
    public Task<Result<IReadOnlyList<ProductDetailDto>>> GetProductDetailsAsync(Guid restaurantId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ProductDetailDto>>(Uri("api/v1/menu/products/details", ("restaurantId", restaurantId)), ct);

    /// <summary>The whole menu, read page by page.</summary>
    public async Task<Result<IReadOnlyList<ProductSummaryDto>>> GetAllProductsAsync(
        Guid? restaurantId, CancellationToken ct = default)
    {
        const int pageSize = 200;
        var all = new List<ProductSummaryDto>();
        for (var page = 1; ; page++)
        {
            var result = await GetProductsAsync(restaurantId, page: page, pageSize: pageSize, ct: ct);
            if (!result.IsSuccess) return result;
            all.AddRange(result.Value!);
            if (result.Value!.Count < pageSize) return Result<IReadOnlyList<ProductSummaryDto>>.Ok(all);
        }
    }

    public Task<Result<bool>> SetAvailabilityAsync(Guid productId, bool isAvailable, CancellationToken ct = default) =>
        SendAsync<bool>(HttpMethod.Patch,
            $"api/v1/menu/products/{productId}/availability?isAvailable={(isAvailable ? "true" : "false")}", null, ct);

    /// <param name="quantity">Null to stop counting it.</param>
    public Task<Result<StockResultDto>> SetStockAsync(Guid productId, int? quantity, CancellationToken ct = default) =>
        SendAsync<StockResultDto>(HttpMethod.Put, $"api/v1/menu/products/{productId}/stock", new { quantity }, ct);

    public Task<Result<Guid>> CreateProductAsync(ProductInput product, CancellationToken ct = default) =>
        SendAsync<Guid>(HttpMethod.Post, "api/v1/menu/products", product, ct);

    public Task<Result<Unit>> UpdateProductAsync(Guid productId, ProductInput product, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Put, $"api/v1/menu/products/{productId}", product, ct);

    /// <summary>Replaces every option group of the dish.</summary>
    public Task<Result<Unit>> SetOptionsAsync(
        Guid productId, IReadOnlyList<ProductOptionGroupInput> groups, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Put, $"api/v1/menu/products/{productId}/options", groups, ct);

    /// <summary>Copies the dish with its options; the copy starts off sale.</summary>
    public Task<Result<Guid>> DuplicateProductAsync(Guid productId, string name, CancellationToken ct = default) =>
        SendAsync<Guid>(HttpMethod.Post, $"api/v1/menu/products/{productId}/duplicate", new { name }, ct);

    public Task<Result<Unit>> DeleteProductAsync(Guid productId, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Delete, $"api/v1/menu/products/{productId}", null, ct);

    /// <summary>Uploads a photo and returns its path on the API, to set as a dish's image.</summary>
    public async Task<Result<string>> UploadImageAsync(byte[] image, CancellationToken ct = default)
    {
        // The API reads the format from the bytes, so the name only has to be there.
        using var form = new MultipartFormDataContent { { new ByteArrayContent(image), "file", "photo" } };
        return await PostContentAsync<string>("api/v1/menu/images", form, ct);
    }

    public Task<Result<Guid>> CreateCategoryAsync(
        Guid restaurantId, string name, int sortOrder, CancellationToken ct = default) =>
        SendAsync<Guid>(HttpMethod.Post, "api/v1/menu/categories", new { restaurantId, name, sortOrder }, ct);

    public Task<Result<Unit>> RenameCategoryAsync(Guid categoryId, string name, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Put, $"api/v1/menu/categories/{categoryId}", new { name }, ct);

    public Task<Result<Unit>> SetCategoryHiddenAsync(Guid categoryId, bool isHidden, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Put, $"api/v1/menu/categories/{categoryId}", new { isHidden }, ct);

    /// <param name="categoryIds">In the order they are to be shown.</param>
    public Task<Result<Unit>> ReorderCategoriesAsync(IReadOnlyList<Guid> categoryIds, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Put, "api/v1/menu/categories/order",
            categoryIds.Select((id, i) => new { categoryId = id, sortOrder = i }).ToList(), ct);
}
