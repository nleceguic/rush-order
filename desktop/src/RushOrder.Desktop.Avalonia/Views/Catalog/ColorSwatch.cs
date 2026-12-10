using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace RushOrder.Desktop.Avalonia.Views.Catalog;

/// <summary>A colour chip with its name and hex value, read from the token resources so the
/// catalog always shows what the app actually uses.</summary>
public sealed class ColorSwatch : UserControl
{
    public static readonly StyledProperty<string?> ColorKeyProperty =
        AvaloniaProperty.Register<ColorSwatch, string?>(nameof(ColorKey));

    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<ColorSwatch, string?>(nameof(Label));

    public string? ColorKey
    {
        get => GetValue(ColorKeyProperty);
        set => SetValue(ColorKeyProperty, value);
    }

    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    protected override void OnAttachedToLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnAttachedToLogicalTree(e);
        Build();
    }

    private void Build()
    {
        if (ColorKey is null || !this.TryFindResource(ColorKey, ActualThemeVariant, out var value) || value is not Color color)
        {
            throw new InvalidOperationException($"No colour token named '{ColorKey}'.");
        }

        var chip = new Border
        {
            Height = 64,
            Background = new SolidColorBrush(color),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)this.FindResource(ActualThemeVariant, "RadiusLg")!,
            BorderBrush = this.FindResource(ActualThemeVariant, "DarkBorderBrush") as IBrush,
        };
        var name = new TextBlock { Text = Label, FontSize = 13, FontWeight = FontWeight.SemiBold };
        var hex = new TextBlock { Text = $"#{color.R:X2}{color.G:X2}{color.B:X2}", FontSize = 12 };
        hex.Classes.AddRange(["mono", "muted"]);

        Content = new StackPanel { Spacing = 8, Orientation = Orientation.Vertical, Children = { chip, name, hex } };
    }
}
