namespace RushOrder.Desktop.Avalonia.Navigation;

public interface INavigationService
{
    object? CurrentViewModel { get; }
    event Action<object?>? Navigated;

    /// <summary>Navigates to a registered route, or to <see cref="PlaceholderViewModel"/>
    /// carrying <paramref name="routeKey"/> if nothing is registered for it yet, so links
    /// to modules that are not built ("orders/kanban", "tables/floorplan", "orders/new",
    /// "menu/products") still navigate somewhere instead of failing.</summary>
    void NavigateTo(string routeKey, object? parameter = null);

    /// <summary>Registers a factory for a route key, replacing the placeholder with a
    /// real view model.</summary>
    void Register(string routeKey, Func<object?, object> factory);
}
