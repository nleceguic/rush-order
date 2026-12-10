namespace RushOrder.Desktop.Avalonia.Navigation;

/// <summary>Moves between the screens of one shift. Each screen is built the first time it is
/// visited and kept until the shift ends, so going back finds it as it was left: same filters,
/// same scroll, no reload. Disposing the service disposes every screen it built.</summary>
public interface INavigationService : IDisposable
{
    object? CurrentViewModel { get; }
    string? CurrentRoute { get; }
    event Action<object?>? Navigated;

    /// <summary>Navigates to a registered route, or to a <see cref="PlaceholderViewModel"/>
    /// carrying <paramref name="routeKey"/> if no screen is registered for it yet.</summary>
    void NavigateTo(string routeKey, object? parameter = null);

    void Register(string routeKey, Func<object?, object> factory);
}
