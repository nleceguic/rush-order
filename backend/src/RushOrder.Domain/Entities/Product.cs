using RushOrder.Domain.Common;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;
using RushOrder.Domain.ValueObjects;

namespace RushOrder.Domain.Entities;

public sealed class Product : TenantEntity
{
    private readonly List<string> _allergens = [];
    private readonly List<ProductTag> _tags = [];
    private readonly List<ProductOptionGroup> _optionGroups = [];

    public Guid CategoryId { get; private set; }
    public Guid RestaurantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public Money Price { get; private set; } = null!;
    public string? ImageUrl { get; private set; }
    public IReadOnlyList<string> Allergens => _allergens.AsReadOnly();
    public IReadOnlyList<ProductTag> Tags => _tags.AsReadOnly();
    public bool IsAvailable { get; private set; } = true;
    public bool StockTracking { get; private set; }
    public int? StockQuantity { get; private set; }

    /// <summary>At or below this many units left, staff are told the product is running out.</summary>
    public const int LowStockThreshold = 5;
    public int SortOrder { get; private set; }
    public int PreparationMinutes { get; private set; }
    public IReadOnlyList<ProductOptionGroup> OptionGroups => _optionGroups.AsReadOnly();

    private Product() { } // EF Core

    private Product(
        Guid tenantId,
        Guid restaurantId,
        Guid categoryId,
        string name,
        Money price,
        int preparationMinutes) : base(tenantId)
    {
        if (restaurantId == Guid.Empty) throw new ArgumentException("RestaurantId cannot be empty.", nameof(restaurantId));
        if (categoryId == Guid.Empty) throw new ArgumentException("CategoryId cannot be empty.", nameof(categoryId));
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(price);
        if (preparationMinutes < 0) throw new ArgumentException("PreparationMinutes cannot be negative.", nameof(preparationMinutes));

        RestaurantId = restaurantId;
        CategoryId = categoryId;
        Name = name.Trim();
        Price = price;
        PreparationMinutes = preparationMinutes;
    }

    public static Product Create(
        Guid tenantId,
        Guid restaurantId,
        Guid categoryId,
        string name,
        Money price,
        int preparationMinutes = 10)
        => new(tenantId, restaurantId, categoryId, name, price, preparationMinutes);

    public void UpdateDetails(string name, string? description, Money price, int preparationMinutes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(price);
        Name = name.Trim();
        Description = description?.Trim();
        Price = price;
        PreparationMinutes = preparationMinutes;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetAvailability(bool isAvailable)
    {
        if (IsAvailable == isAvailable) return;
        IsAvailable = isAvailable;
        UpdatedAt = DateTimeOffset.UtcNow;
        RaiseDomainEvent(new ProductAvailabilityChangedEvent(Id, RestaurantId, isAvailable));
    }

    public void EnableStockTracking(int initialQuantity)
    {
        if (initialQuantity < 0) throw new ArgumentException("Initial quantity cannot be negative.", nameof(initialQuantity));
        StockTracking = true;
        StockQuantity = initialQuantity;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>Sets how many units are left, or stops counting them when null. Restocking a
    /// product that had run out puts it back on sale.</summary>
    public void SetStock(int? quantity)
    {
        if (quantity is null)
        {
            StockTracking = false;
            StockQuantity = null;
            UpdatedAt = DateTimeOffset.UtcNow;
            return;
        }

        var hadRunOut = StockTracking && (StockQuantity ?? 0) == 0;
        EnableStockTracking(quantity.Value);
        if (quantity == 0) SetAvailability(false);
        else if (hadRunOut) SetAvailability(true);
        if (quantity <= LowStockThreshold) RaiseDomainEvent(new ProductStockLowEvent(Id, RestaurantId, Name, quantity.Value));
    }

    public void AdjustStock(int delta)
    {
        if (!StockTracking)
            throw new InvalidOperationException("Stock tracking is not enabled for this product.");
        var newQty = (StockQuantity ?? 0) + delta;
        if (newQty < 0) throw new InvalidOperationException("Stock quantity cannot go below zero.");
        StockQuantity = newQty;
        if (StockQuantity == 0) SetAvailability(false);
        if (newQty <= LowStockThreshold) RaiseDomainEvent(new ProductStockLowEvent(Id, RestaurantId, Name, newQty));
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MoveToCategory(Guid categoryId)
    {
        if (categoryId == Guid.Empty) throw new ArgumentException("CategoryId cannot be empty.", nameof(categoryId));
        CategoryId = categoryId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void AddAllergen(string allergen)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(allergen);
        if (!_allergens.Contains(allergen)) _allergens.Add(allergen.Trim());
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void RemoveAllergen(string allergen)
    {
        _allergens.Remove(allergen);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void AddTag(ProductTag tag)
    {
        if (!_tags.Contains(tag)) _tags.Add(tag);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void RemoveTag(ProductTag tag)
    {
        _tags.Remove(tag);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetSortOrder(int order)
    {
        SortOrder = order;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetImage(string? imageUrl)
    {
        ImageUrl = imageUrl;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetOptionGroups(IEnumerable<ProductOptionGroupSpec> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        var built = groups
            .Select(g => new ProductOptionGroup(
                g.Id ?? Guid.NewGuid(),
                g.Name,
                g.Selection,
                g.Required,
                g.MaxSelections,
                g.Options.Select(o => new ProductOption(o.Id ?? Guid.NewGuid(), o.Name, o.Supplement, o.IsAvailable))))
            .ToList();

        // A guest's cart refers to options by id, so an id must name exactly one option.
        var groupIds = built.Select(g => g.Id).ToList();
        var optionIds = built.SelectMany(g => g.Options).Select(o => o.Id).ToList();
        if (groupIds.Distinct().Count() != groupIds.Count || optionIds.Distinct().Count() != optionIds.Count)
            throw new ArgumentException("Option group and option ids must be unique within a product.", nameof(groups));

        _optionGroups.Clear();
        _optionGroups.AddRange(built);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    // Prices one unit with the options a guest picked and checks the picks against
    // each group's rules. The client shows the same total, but only this one is charged.
    public PricedSelection PriceSelection(IReadOnlyCollection<Guid> optionIds)
    {
        ArgumentNullException.ThrowIfNull(optionIds);

        if (optionIds.Distinct().Count() != optionIds.Count)
            throw new InvalidOperationException($"An option of '{Name}' was picked twice.");

        var known = _optionGroups.SelectMany(g => g.Options).Select(o => o.Id).ToHashSet();
        var unknown = optionIds.Where(id => !known.Contains(id)).ToList();
        if (unknown.Count > 0)
            throw new InvalidOperationException($"Option {unknown[0]} does not belong to '{Name}'.");

        var price = Price;
        var modifiers = new List<string>();
        var picks = new List<Guid>();

        foreach (var group in _optionGroups)
        {
            var picked = group.Options.Where(o => optionIds.Contains(o.Id)).ToList();

            if (group.Required && picked.Count == 0)
                throw new InvalidOperationException($"Choose an option for '{group.Name}' in '{Name}'.");

            var limit = group.Selection == OptionSelection.Single ? 1 : group.MaxSelections ?? group.Options.Count;
            if (picked.Count > limit)
                throw new InvalidOperationException($"At most {limit} options can be chosen for '{group.Name}' in '{Name}'.");

            foreach (var option in picked)
            {
                if (!option.IsAvailable)
                    throw new InvalidOperationException($"'{option.Name}' is not available for '{Name}'.");

                price += new Money(option.Supplement, Price.Currency);
                modifiers.Add($"{group.Name}: {option.Name}");
                picks.Add(option.Id);
            }
        }

        return new PricedSelection(price, modifiers, picks);
    }
}
