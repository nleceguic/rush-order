using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using RushOrder.Desktop.Avalonia.ViewModels.Access;

namespace RushOrder.Desktop.Avalonia.Views.Access;

public partial class LoginView : UserControl
{
    private TopLevel? _topLevel;

    public LoginView() => InitializeComponent();
    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    // The whole window listens, so a PIN can be typed without first clicking anything; the
    // tunnelling handler also stops Enter from pressing whichever key button has focus.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, OnKeyDown);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is LoginViewModel vm && vm.HandleKey(e.Key)) e.Handled = true;
    }
}
