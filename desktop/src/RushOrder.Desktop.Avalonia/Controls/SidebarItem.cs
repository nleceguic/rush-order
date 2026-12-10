using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>An entry in the sidebar. It is a radio button so the active section is the
/// checked one, arrow keys move between entries and a screen reader announces the selection.
/// <see cref="BadgeCount"/> shows a count pill (pending orders) when above zero.</summary>
public sealed class SidebarItem : RadioButton
{
    public static readonly StyledProperty<Geometry?> IconProperty =
        AvaloniaProperty.Register<SidebarItem, Geometry?>(nameof(Icon));

    public static readonly StyledProperty<int> BadgeCountProperty =
        AvaloniaProperty.Register<SidebarItem, int>(nameof(BadgeCount));

    public Geometry? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public int BadgeCount
    {
        get => GetValue(BadgeCountProperty);
        set => SetValue(BadgeCountProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BadgeCountProperty) PseudoClasses.Set(":has-badge", BadgeCount > 0);
    }
}
