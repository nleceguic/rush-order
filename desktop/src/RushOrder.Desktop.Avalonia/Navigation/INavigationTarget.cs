namespace RushOrder.Desktop.Avalonia.Navigation;

/// <summary>A screen that reacts to the parameter of each visit. Screens are cached for the shift,
/// so the factory only sees the first parameter; this is called on every visit, the first one
/// included.</summary>
public interface INavigationTarget
{
    void OnNavigatedTo(object? parameter);
}
