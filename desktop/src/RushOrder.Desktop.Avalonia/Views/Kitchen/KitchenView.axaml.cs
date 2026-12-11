using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using RushOrder.Desktop.Avalonia.ViewModels.Kitchen;

namespace RushOrder.Desktop.Avalonia.Views.Kitchen;

public partial class KitchenView : UserControl
{
    private TopLevel? _window;

    public KitchenView() => AvaloniaXamlLoader.Load(this);

    // A bump bar types wherever the focus is, so its keys are read from the whole window, before
    // the focused button can take Enter for itself.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this);
        _window?.AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _window?.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
        _window = null;
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || DataContext is not KitchenViewModel kitchen) return;
        e.Handled = e.Key switch
        {
            >= Key.D1 and <= Key.D9 => kitchen.SelectTicket(e.Key - Key.D0),
            >= Key.NumPad1 and <= Key.NumPad9 => kitchen.SelectTicket(e.Key - Key.NumPad0),
            Key.Enter => kitchen.BumpSelected(),
            _ => false,
        };
    }
}
