using RushOrder.Domain.Entities;

namespace RushOrder.Application.Products.DTOs;

public record ProductDetailDto(
    Guid Id,
    Guid CategoryId,
    Guid RestaurantId,
    string Name,
    string? Description,
    decimal Price,
    string Currency,
    string? ImageUrl,
    IReadOnlyList<string> Allergens,
    IReadOnlyList<string> Tags,
    bool IsAvailable,
    bool StockTracking,
    int? StockQuantity,
    int SortOrder,
    int PreparationMinutes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ProductOptionGroupDto> OptionGroups)
{
    public static ProductDetailDto From(Product product) => new(
        product.Id,
        product.CategoryId,
        product.RestaurantId,
        product.Name,
        product.Description,
        product.Price.Amount,
        product.Price.Currency,
        product.ImageUrl,
        product.Allergens,
        product.Tags.Select(t => t.ToString()).ToList().AsReadOnly(),
        product.IsAvailable,
        product.StockTracking,
        product.StockQuantity,
        product.SortOrder,
        product.PreparationMinutes,
        product.CreatedAt,
        product.UpdatedAt,
        ProductOptionGroupDto.From(product.OptionGroups));
}
