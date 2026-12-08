using RushOrder.Domain.Entities;

namespace RushOrder.Application.Products.DTOs;

// Selection is "single" or "multiple". Supplement is added to the product price per unit.
public record ProductOptionGroupDto(
    Guid Id,
    string Name,
    string Selection,
    bool Required,
    int? MaxSelections,
    IReadOnlyList<ProductOptionDto> Options)
{
    public static IReadOnlyList<ProductOptionGroupDto> From(IEnumerable<ProductOptionGroup> groups) =>
        groups
            .Select(g => new ProductOptionGroupDto(
                g.Id,
                g.Name,
                g.Selection == OptionSelection.Single ? "single" : "multiple",
                g.Required,
                g.MaxSelections,
                g.Options
                    .Select(o => new ProductOptionDto(o.Id, o.Name, o.Supplement, o.IsAvailable))
                    .ToList()
                    .AsReadOnly()))
            .ToList()
            .AsReadOnly();
}

public record ProductOptionDto(Guid Id, string Name, decimal Supplement, bool IsAvailable);
