using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>A 44 × 44 button that shows only an icon. A screen reader has nothing to read on it
/// but its accessible name, so <c>AutomationProperties.Name</c> is required: the button throws
/// when it loads without one, which any view test that opens the screen catches. The name is
/// also shown as the tooltip for mouse users.</summary>
public sealed class IconButton : Button
{
    public static readonly StyledProperty<Geometry?> IconProperty =
        AvaloniaProperty.Register<IconButton, Geometry?>(nameof(Icon));

    public Geometry? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        var name = AutomationProperties.GetName(this);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException(
                $"An {nameof(IconButton)} needs AutomationProperties.Name: it has no visible text to read.");
        }
        if (ToolTip.GetTip(this) is null) ToolTip.SetTip(this, name);
    }
}
