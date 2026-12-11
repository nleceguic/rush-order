using Avalonia;
using Avalonia.Controls;

namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>Lays its children out in as many equal columns as fit at <see cref="MinColumnWidth"/>,
/// in reading order. The cards of a row are as tall as the tallest of them.</summary>
public sealed class AdaptiveGrid : Panel
{
    public static readonly StyledProperty<double> MinColumnWidthProperty =
        AvaloniaProperty.Register<AdaptiveGrid, double>(nameof(MinColumnWidth), 260);

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<AdaptiveGrid, double>(nameof(Spacing), 16);

    static AdaptiveGrid() => AffectsMeasure<AdaptiveGrid>(MinColumnWidthProperty, SpacingProperty);

    public double MinColumnWidth { get => GetValue(MinColumnWidthProperty); set => SetValue(MinColumnWidthProperty, value); }
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (columns, width) = Columns(availableSize.Width);
        foreach (var child in Children) child.Measure(new Size(width, double.PositiveInfinity));

        var rows = RowHeights(columns);
        return new Size(
            columns * width + (columns - 1) * Spacing,
            rows.Sum() + Math.Max(0, rows.Count - 1) * Spacing);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (columns, width) = Columns(finalSize.Width);
        var rows = RowHeights(columns);
        var y = 0.0;
        for (var row = 0; row < rows.Count; row++)
        {
            for (var column = 0; column < columns && row * columns + column < Children.Count; column++)
                Children[row * columns + column].Arrange(
                    new Rect(column * (width + Spacing), y, width, rows[row]));
            y += rows[row] + Spacing;
        }
        return finalSize;
    }

    private (int Count, double Width) Columns(double available)
    {
        if (double.IsInfinity(available)) return (Math.Max(1, Children.Count), MinColumnWidth);
        var count = Math.Max(1, (int)((available + Spacing) / (MinColumnWidth + Spacing)));
        return (count, Math.Max(0, (available - (count - 1) * Spacing) / count));
    }

    private List<double> RowHeights(int columns) =>
        [.. Children.Chunk(columns).Select(row => row.Max(c => c.DesiredSize.Height))];
}
