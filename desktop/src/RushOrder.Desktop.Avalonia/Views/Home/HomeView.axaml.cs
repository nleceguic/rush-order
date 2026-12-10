using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using RushOrder.Desktop.Avalonia.ViewModels.Home;

namespace RushOrder.Desktop.Avalonia.Views.Home;

public partial class HomeView : UserControl
{
    private TopLevel? _topLevel;

    public HomeView()
    {
        AvaloniaXamlLoader.Load(this);
        var search = this.FindControl<TextBox>("SearchBox")!;
        search.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        search.GotFocus += (_, _) => _ = (DataContext as HomeViewModel)?.Search.LoadDishesAsync();
    }

    /// <summary>Ctrl+K reaches the search from anywhere in the window, not only when focus is
    /// already inside this screen.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.K || !e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        var search = this.FindControl<TextBox>("SearchBox")!;
        search.Focus(NavigationMethod.Tab);
        search.SelectAll();
        e.Handled = true;
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not HomeViewModel vm) return;
        switch (e.Key)
        {
            case Key.Enter:
                vm.Search.OpenFirstCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                vm.Search.CloseCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }
}
