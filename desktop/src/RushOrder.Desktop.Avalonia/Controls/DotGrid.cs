using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>A field of small dots on a regular grid, the backdrop of the floor plan.</summary>
public sealed class DotGrid : Control
{
    public static readonly StyledProperty<IBrush?> DotBrushProperty =
        AvaloniaProperty.Register<DotGrid, IBrush?>(nameof(DotBrush));

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<DotGrid, double>(nameof(Spacing), 24);

    static DotGrid() => AffectsRender<DotGrid>(DotBrushProperty, SpacingProperty);

    public IBrush? DotBrush
    {
        get => GetValue(DotBrushProperty);
        set => SetValue(DotBrushProperty, value);
    }

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (DotBrush is not { } brush || Spacing <= 0) return;
        var size = Bounds.Size;
        for (var y = Spacing / 2; y < size.Height; y += Spacing)
            for (var x = Spacing / 2; x < size.Width; x += Spacing)
                context.DrawEllipse(brush, null, new Point(x, y), 1, 1);
    }
}
