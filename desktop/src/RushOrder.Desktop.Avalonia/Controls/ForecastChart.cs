using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using RushOrder.Desktop.Avalonia.ViewModels.Home;

namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>Bars per hour: the forecast as a wide grey bar, what was sold as a narrower ember bar
/// in front of it, and the hour underneath. Both share one scale, set by the tallest of either.</summary>
public sealed class ForecastChart : Control
{
    private const double Gap = 10;
    private const double LabelHeight = 22;
    private const double ActualWidthShare = 0.6;
    private const double Radius = 4;
    // A day with few hours still reads as bars, not as one wide block.
    private const double MaxColumnWidth = 64;

    public static readonly StyledProperty<IReadOnlyList<ForecastBar>?> BarsProperty =
        AvaloniaProperty.Register<ForecastChart, IReadOnlyList<ForecastBar>?>(nameof(Bars));

    static ForecastChart() => AffectsRender<ForecastChart>(BarsProperty);

    public IReadOnlyList<ForecastBar>? Bars
    {
        get => GetValue(BarsProperty);
        set => SetValue(BarsProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var bars = Bars;
        if (bars is null || bars.Count == 0 || Bounds.Width <= 0) return;

        var plotHeight = Math.Max(0, Bounds.Height - LabelHeight);
        var column = Math.Min(MaxColumnWidth, (Bounds.Width - Gap * (bars.Count - 1)) / bars.Count);
        var start = (Bounds.Width - (column * bars.Count + Gap * (bars.Count - 1))) / 2;
        var max = Math.Max(1, bars.Max(b => Math.Max(b.Predicted, b.Actual)));
        var predicted = Brush("DarkBorderStrongBrush");
        var actual = Brush("BrandEmberBrush");
        var label = Brush("DarkTextFaintBrush");
        var typeface = new Typeface(this.TryFindResource("FontMono", out var font) && font is FontFamily mono ? mono : FontFamily.Default);

        for (var i = 0; i < bars.Count; i++)
        {
            var left = start + i * (column + Gap);
            DrawBar(context, predicted, left, column, bars[i].Predicted / max * plotHeight, plotHeight);
            var actualWidth = column * ActualWidthShare;
            DrawBar(context, actual, left + (column - actualWidth) / 2, actualWidth, bars[i].Actual / max * plotHeight, plotHeight);

            var text = new FormattedText(bars[i].Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, 12, label);
            context.DrawText(text, new Point(left + (column - text.Width) / 2, plotHeight + (LabelHeight - text.Height) / 2 + 2));
        }

        context.DrawLine(new Pen(Brush("DarkBorderBrush"), 1), new Point(0, plotHeight + 0.5), new Point(Bounds.Width, plotHeight + 0.5));
    }

    private static void DrawBar(DrawingContext context, IBrush? brush, double left, double width, double height, double bottom)
    {
        if (height <= 0 || width <= 0) return;
        var radius = Math.Min(Radius, Math.Min(height, width / 2));
        context.DrawRectangle(brush, null, new RoundedRect(new Rect(left, bottom - height, width, height), radius, radius, 0, 0));
    }

    private IBrush? Brush(string key) => this.TryFindResource(key, out var value) ? value as IBrush : null;
}
