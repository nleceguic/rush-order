using RushOrder.Desktop.Avalonia.Navigation;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Navigation;

public class NavigationServiceTests
{
    [Fact]
    public void NavigateTo_unknown_route_resolves_to_PlaceholderViewModel_with_the_route_key()
    {
        using var nav = new NavigationService();

        nav.NavigateTo("orders/kanban");

        var placeholder = Assert.IsType<PlaceholderViewModel>(nav.CurrentViewModel);
        Assert.Equal("orders/kanban", placeholder.RouteKey);
        Assert.Equal("orders/kanban", nav.CurrentRoute);
    }

    [Fact]
    public void NavigateTo_raises_Navigated_with_the_new_view_model()
    {
        using var nav = new NavigationService();
        object? raised = null;
        nav.Navigated += vm => raised = vm;

        nav.NavigateTo("tables/floorplan");

        Assert.Same(nav.CurrentViewModel, raised);
    }

    [Fact]
    public void A_screen_is_built_once_and_kept_when_navigating_away()
    {
        using var nav = new NavigationService();
        var built = 0;
        var screen = new DisposableScreen();
        nav.Register("tables", _ => { built++; return screen; });

        nav.NavigateTo("tables");
        nav.NavigateTo("orders");
        nav.NavigateTo("tables");

        Assert.Equal(1, built);
        Assert.Same(screen, nav.CurrentViewModel);
        Assert.False(screen.WasDisposed);
    }

    [Fact]
    public void Disposing_the_navigation_disposes_every_screen_it_built()
    {
        var nav = new NavigationService();
        var tables = new DisposableScreen();
        var orders = new DisposableScreen();
        nav.Register("tables", _ => tables);
        nav.Register("orders", _ => orders);
        nav.NavigateTo("tables");
        nav.NavigateTo("orders");

        nav.Dispose();

        Assert.True(tables.WasDisposed);
        Assert.True(orders.WasDisposed);
        Assert.Null(nav.CurrentViewModel);
        Assert.Throws<ObjectDisposedException>(() => nav.NavigateTo("tables"));
    }

    private sealed class DisposableScreen : IDisposable
    {
        public bool WasDisposed { get; private set; }
        public void Dispose() => WasDisposed = true;
    }
}
