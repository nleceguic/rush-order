namespace RushOrder.Application.Common.Interfaces;

/// <summary>
/// Tells the screens showing a restaurant's menu that it changed, once the change is committed.
/// Call it before saving.
/// </summary>
public interface IMenuNotifier
{
    /// <summary>Something guests and staff read changed: a dish, its price, a category.</summary>
    void MenuChanged(Guid restaurantId);

    /// <summary>Something only staff read changed, such as how many units of a dish are left.</summary>
    void StaffMenuChanged(Guid restaurantId);
}
