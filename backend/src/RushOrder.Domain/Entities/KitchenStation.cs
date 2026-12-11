using RushOrder.Domain.Common;

namespace RushOrder.Domain.Entities;

/// <summary>
/// A section of the kitchen (hot, cold, desserts) with a screen of its own, and the menu
/// categories whose dishes it cooks.
/// </summary>
public sealed class KitchenStation : TenantEntity
{
    public const int MaxNameLength = 40;

    private readonly List<Guid> _categoryIds = [];

    public Guid RestaurantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }
    public IReadOnlyList<Guid> CategoryIds => _categoryIds;

    private KitchenStation() { } // EF Core

    private KitchenStation(Guid tenantId, Guid restaurantId) : base(tenantId)
    {
        if (restaurantId == Guid.Empty)
            throw new ArgumentException("RestaurantId cannot be empty.", nameof(restaurantId));
        RestaurantId = restaurantId;
    }

    public static KitchenStation Create(
        Guid tenantId, Guid restaurantId, string name, int sortOrder, IEnumerable<Guid> categoryIds)
    {
        var station = new KitchenStation(tenantId, restaurantId);
        station.Update(name, sortOrder, categoryIds);
        return station;
    }

    public void Update(string name, int sortOrder, IEnumerable<Guid> categoryIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        if (trimmed.Length > MaxNameLength)
            throw new ArgumentException($"Station name cannot exceed {MaxNameLength} characters.", nameof(name));

        Name = trimmed;
        SortOrder = sortOrder;
        var ids = categoryIds.Distinct().ToList();
        _categoryIds.Clear();
        _categoryIds.AddRange(ids);
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
