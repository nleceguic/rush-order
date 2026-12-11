using RushOrder.Domain.Entities;

namespace RushOrder.Application.Products.DTOs;

public record ProductSummaryDto(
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
    IReadOnlyList<string> Allergens,
    IReadOnlyList<string> Tags,
    bool StockTracking,
    int? StockQuantity)
{
    public static ProductSummaryDto From(Product p) => new(
        p.Id, p.CategoryId, p.Name, p.Description,
        p.Price.Amount, p.Price.Currency,
        p.ImageUrl, p.IsAvailable, p.SortOrder, p.PreparationMinutes,
        p.Allergens,
        p.Tags.Select(t => t.ToString()).ToList(),
        p.StockTracking, p.StockQuantity);
}
