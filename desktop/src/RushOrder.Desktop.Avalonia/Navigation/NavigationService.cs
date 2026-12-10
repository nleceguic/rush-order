namespace RushOrder.Desktop.Avalonia.Navigation;

public sealed class NavigationService : INavigationService
{
    private readonly Dictionary<string, Func<object?, object>> _routes = new();
    private readonly Dictionary<string, object> _screens = new();
    private bool _disposed;

    public object? CurrentViewModel { get; private set; }
    public string? CurrentRoute { get; private set; }
    public event Action<object?>? Navigated;

    public void Register(string routeKey, Func<object?, object> factory) => _routes[routeKey] = factory;

    public void NavigateTo(string routeKey, object? parameter = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_screens.TryGetValue(routeKey, out var screen))
        {
            screen = _routes.TryGetValue(routeKey, out var factory)
                ? factory(parameter)
                : new PlaceholderViewModel(routeKey, parameter);
            _screens[routeKey] = screen;
        }

        CurrentRoute = routeKey;
        CurrentViewModel = screen;
        (screen as INavigationTarget)?.OnNavigatedTo(parameter);
        Navigated?.Invoke(screen);
    }

    /// <summary>Disposes every screen built in this shift; they unsubscribe from the hub and stop
    /// their timers there.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Navigated = null;
        foreach (var screen in _screens.Values.OfType<IDisposable>()) screen.Dispose();
        _screens.Clear();
        CurrentViewModel = null;
        CurrentRoute = null;
    }
}
