namespace RushOrder.Desktop.Avalonia.ViewModels.Kitchen;

/// <summary>The dishes struck through on this terminal. It outlives the kitchen screen, which is
/// rebuilt on every shift: the cook coming in finds what the one leaving had done.</summary>
public sealed class StruckDishes
{
    private readonly HashSet<DishKey> _dishes = [];

    public bool Contains(DishKey dish) => _dishes.Contains(dish);

    public void Set(DishKey dish, bool isDone)
    {
        if (isDone) _dishes.Add(dish);
        else _dishes.Remove(dish);
    }

    /// <summary>Drops every dish that is not among <paramref name="open"/>.</summary>
    public void Keep(IReadOnlySet<DishKey> open) => _dishes.RemoveWhere(dish => !open.Contains(dish));
}
